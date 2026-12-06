#!/usr/bin/env bash
# Run the Windows-only WPF smoke suite inside a software-emulated (TCG) Windows VM.
#
# The VM image must already have Windows with Desktop Experience, OpenSSH Server and a
# user that can sign in over SSH. See README.md for how to prepare it once.
#
# This script never touches GitHub Actions. It is a local/offline harness.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
IMAGE="${WINVM_IMAGE:-}"
SSH_USER="${WINVM_USER:-Administrator}"
SSH_KEY="${WINVM_SSH_KEY:-}"
SSH_PORT="${WINVM_SSH_PORT:-2222}"
CPUS="${WINVM_CPUS:-4}"
MEMORY="${WINVM_MEMORY:-8192}"
BOOT_TIMEOUT="${WINVM_BOOT_TIMEOUT:-1800}"
FRESH=0
KEEP_RUNNING=0

usage() {
  cat <<'EOF'
Usage: scripts/windows-vm/run-ui-smoke.sh --image <windows.qcow2> [options]

Required:
  --image PATH            Prepared Windows qcow2 (Desktop Experience + OpenSSH).

Options:
  --user NAME             SSH user (default: Administrator, env WINVM_USER)
  --ssh-key PATH          Private key for that user (env WINVM_SSH_KEY)
  --port PORT             Host SSH port (default: 2222)
  --cpus N                vCPUs (default: 4)
  --memory MB             RAM (default: 8192)
  --boot-timeout SECONDS  Wait for SSH after boot (default: 1800)
  --fresh                 Discard the reusable overlay and boot the base image again
  --keep-running          Leave the VM running after the run (debugging)
  -h, --help              Show this help

The base image is never modified. A qcow2 overlay is kept in
artifacts/windows-vm/ so the .NET SDK install is reused between runs.
EOF
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --image) IMAGE="$2"; shift 2 ;;
    --user) SSH_USER="$2"; shift 2 ;;
    --ssh-key) SSH_KEY="$2"; shift 2 ;;
    --port) SSH_PORT="$2"; shift 2 ;;
    --cpus) CPUS="$2"; shift 2 ;;
    --memory) MEMORY="$2"; shift 2 ;;
    --boot-timeout) BOOT_TIMEOUT="$2"; shift 2 ;;
    --fresh) FRESH=1; shift ;;
    --keep-running) KEEP_RUNNING=1; shift ;;
    -h|--help) usage; exit 0 ;;
    *) echo "Unknown argument: $1" >&2; usage >&2; exit 2 ;;
  esac
done

[[ -n "$IMAGE" ]] || { echo "--image (or WINVM_IMAGE) is required." >&2; exit 2; }
[[ -f "$IMAGE" ]] || { echo "Image not found: $IMAGE" >&2; exit 2; }
command -v qemu-system-x86_64 >/dev/null || { echo "qemu-system-x86_64 is not installed." >&2; exit 2; }
command -v qemu-img >/dev/null || { echo "qemu-img is not installed." >&2; exit 2; }
command -v ssh >/dev/null || { echo "ssh is not installed." >&2; exit 2; }
command -v scp >/dev/null || { echo "scp is not installed." >&2; exit 2; }
command -v tar >/dev/null || { echo "tar is not installed." >&2; exit 2; }
command -v iconv >/dev/null || { echo "iconv is not installed." >&2; exit 2; }
command -v base64 >/dev/null || { echo "base64 is not installed." >&2; exit 2; }
command -v realpath >/dev/null || { echo "realpath is not installed." >&2; exit 2; }

WORK="$ROOT/artifacts/windows-vm"
OVERLAY="$WORK/overlay.qcow2"
mkdir -p "$WORK/results" "$WORK/logs"

if [[ "$FRESH" -eq 1 ]]; then
  rm -f "$OVERLAY"
fi

if [[ ! -f "$OVERLAY" ]]; then
  echo "Creating overlay from $IMAGE"
  qemu-img create -q -f qcow2 -F qcow2 -b "$(realpath "$IMAGE")" "$OVERLAY"
fi

SSH_OPTS=(-p "$SSH_PORT" -o BatchMode=yes -o StrictHostKeyChecking=no -o UserKnownHostsFile=/dev/null
          -o ConnectTimeout=5 -o ServerAliveInterval=30)
SCP_OPTS=(-P "$SSH_PORT" -o BatchMode=yes -o StrictHostKeyChecking=no -o UserKnownHostsFile=/dev/null
          -o ConnectTimeout=5)
if [[ -n "$SSH_KEY" ]]; then
  SSH_OPTS+=(-i "$SSH_KEY")
  SCP_OPTS+=(-i "$SSH_KEY")
fi
TARGET="$SSH_USER@127.0.0.1"

echo "Starting TCG Windows VM (${CPUS} vCPU, ${MEMORY} MB); first boot can take many minutes."
qemu-system-x86_64 \
  -name pgc-ui-smoke \
  -machine pc,accel=tcg \
  -cpu max \
  -smp "$CPUS" \
  -m "$MEMORY" \
  -drive "file=$OVERLAY,format=qcow2,if=ide" \
  -netdev "user,id=net0,hostfwd=tcp:127.0.0.1:${SSH_PORT}-:22" \
  -device e1000,netdev=net0 \
  -display none \
  -serial "file:$WORK/logs/serial.log" \
  -no-reboot \
  >"$WORK/logs/qemu.log" 2>&1 &
QEMU_PID=$!

cleanup() {
  if [[ "$KEEP_RUNNING" -eq 1 ]]; then
    echo "VM left running (pid $QEMU_PID, ssh port $SSH_PORT)."
    return
  fi
  if kill -0 "$QEMU_PID" 2>/dev/null; then
    ssh "${SSH_OPTS[@]}" "$TARGET" "shutdown /s /t 0" >/dev/null 2>&1 || true
    for _ in $(seq 1 30); do
      kill -0 "$QEMU_PID" 2>/dev/null || break
      sleep 2
    done
    kill "$QEMU_PID" 2>/dev/null || true
    wait "$QEMU_PID" 2>/dev/null || true
  fi
}
trap cleanup EXIT

echo "Waiting for SSH (timeout ${BOOT_TIMEOUT}s)..."
deadline=$((SECONDS + BOOT_TIMEOUT))
until ssh "${SSH_OPTS[@]}" "$TARGET" "echo ready" >/dev/null 2>&1; do
  if ! kill -0 "$QEMU_PID" 2>/dev/null; then
    echo "QEMU exited before SSH became ready. See $WORK/logs/qemu.log" >&2
    exit 1
  fi
  if [[ $SECONDS -ge $deadline ]]; then
    echo "SSH did not become ready in ${BOOT_TIMEOUT}s." >&2
    exit 1
  fi
  sleep 10
done

ARCHIVE="$WORK/repo.tgz"
rm -f "$ARCHIVE"
echo "Packing the working tree..."
tar -czf "$ARCHIVE" -C "$ROOT" \
  --exclude=.git --exclude=artifacts --exclude='*/bin' --exclude='*/obj' \
  --exclude='.vs' --exclude='TestResults' .

echo "Uploading repository..."
scp "${SCP_OPTS[@]}" "$ARCHIVE" "$TARGET:C:/pgc-repo.tgz" >/dev/null

# Base64 of a UTF-16LE PowerShell command avoids cmd.exe quoting problems over OpenSSH.
PS="\$ErrorActionPreference='Stop'; New-Item -ItemType Directory -Force C:\\pgc | Out-Null; if (Test-Path C:\\pgc\\repo) { Remove-Item -Recurse -Force C:\\pgc\\repo }; New-Item -ItemType Directory -Force C:\\pgc\\repo | Out-Null; tar -xzf C:\\pgc-repo.tgz -C C:\\pgc\\repo; & C:\\pgc\\repo\\scripts\\windows-vm\\Invoke-UiSmoke.ps1 -RepoRoot C:\\pgc\\repo"
ENCODED="$(printf '%s' "$PS" | iconv -f UTF-8 -t UTF-16LE | base64 -w0)"

echo "Running the WPF smoke suite in the guest..."
set +e
ssh "${SSH_OPTS[@]}" "$TARGET" "powershell -NoProfile -ExecutionPolicy Bypass -EncodedCommand $ENCODED" 2>&1 \
  | tee "$WORK/logs/smoke.log"
SSH_STATUS=${PIPESTATUS[0]}
set -e

rm -rf "$WORK/results"
mkdir -p "$WORK/results"
scp -r "${SCP_OPTS[@]}" "$TARGET:C:/pgc/results/." "$WORK/results/" >/dev/null 2>&1 || true

echo
echo "Smoke results copied to $WORK/results"
find "$WORK/results" -maxdepth 2 -type f -printf '  %P\n' 2>/dev/null || true

if [[ "$SSH_STATUS" -ne 0 ]]; then
  echo "Smoke suite failed (ssh exit $SSH_STATUS). See $WORK/results and $WORK/logs." >&2
  exit "$SSH_STATUS"
fi

echo "Smoke suite passed."
