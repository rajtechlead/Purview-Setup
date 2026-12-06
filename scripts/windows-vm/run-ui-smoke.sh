#!/usr/bin/env bash
# Run the Windows-only WPF smoke suite inside a software-emulated (TCG) Windows VM.
# The image must have Windows Desktop Experience, OpenSSH Server and the SSH key
# installed for the chosen user. See README.md.
#
# This script never touches GitHub Actions. It is a local/offline harness.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
WORK="$ROOT/artifacts/windows-vm"
OVERLAY="$WORK/overlay.qcow2"
ARCHIVE="$WORK/pgc-repo.tgz"
RUNNER="$WORK/pgc-invoke.ps1"
IMAGE=""
SSH_USER="Administrator"
SSH_KEY=""
SSH_PORT="2222"

die() { echo "$*" >&2; exit 2; }

usage() {
  cat <<'EOF'
Usage: scripts/windows-vm/run-ui-smoke.sh --image <windows.qcow2> --ssh-key <key> [options]

Required:
  --image PATH      Prepared Windows qcow2 (Desktop Experience + OpenSSH).
  --ssh-key PATH    Private key for the guest user.

Options:
  --user NAME       SSH user (default: Administrator)
  --port PORT       Host SSH port (default: 2222)
  -h, --help        Show this help

The base image is never modified. The reusable overlay and logs are kept in
artifacts/windows-vm/. Delete that directory to start with a clean guest.
EOF
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --image) IMAGE="$2"; shift 2 ;;
    --ssh-key) SSH_KEY="$2"; shift 2 ;;
    --user) SSH_USER="$2"; shift 2 ;;
    --port) SSH_PORT="$2"; shift 2 ;;
    -h|--help) usage; exit 0 ;;
    *) die "Unknown argument: $1" ;;
  esac
done

[[ -n "$IMAGE" ]] || die "--image is required."
[[ -n "$SSH_KEY" ]] || die "--ssh-key is required."
[[ -f "$IMAGE" ]] || die "Image not found: $IMAGE"
[[ -f "$SSH_KEY" ]] || die "SSH key not found: $SSH_KEY"

for tool in qemu-system-x86_64 qemu-img ssh scp tar tee find realpath; do
  command -v "$tool" >/dev/null || die "$tool is not installed."
done

IMAGE="$(realpath "$IMAGE")"
mkdir -p "$WORK/results" "$WORK/logs"
if [[ ! -f "$OVERLAY" ]]; then
  echo "Creating overlay from $IMAGE"
  qemu-img create -q -f qcow2 -F qcow2 -b "$IMAGE" "$OVERLAY"
fi

SSH_OPTS=(-p "$SSH_PORT" -i "$SSH_KEY" -o BatchMode=yes -o IdentitiesOnly=yes
          -o StrictHostKeyChecking=no -o UserKnownHostsFile=/dev/null
          -o ConnectTimeout=5 -o ServerAliveInterval=30)
SCP_OPTS=(-P "$SSH_PORT" -i "$SSH_KEY" -o BatchMode=yes -o IdentitiesOnly=yes
          -o StrictHostKeyChecking=no -o UserKnownHostsFile=/dev/null
          -o ConnectTimeout=5)
TARGET="$SSH_USER@127.0.0.1"

echo "Starting TCG Windows VM (4 vCPU, 8192 MB); first boot can take tens of minutes."
qemu-system-x86_64 \
  -name pgc-ui-smoke \
  -machine pc,accel=tcg \
  -cpu max \
  -smp 4 \
  -m 8192 \
  -drive "file=$OVERLAY,format=qcow2,if=ide" \
  -nic "user,model=e1000,hostfwd=tcp:127.0.0.1:${SSH_PORT}-:22" \
  -display none \
  -serial "file:$WORK/logs/serial.log" \
  -no-reboot \
  >"$WORK/logs/qemu.log" 2>&1 &
QEMU_PID=$!

cleanup() {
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

echo "Waiting for SSH (timeout 3600s)..."
deadline=$((SECONDS + 3600))
until ssh "${SSH_OPTS[@]}" "$TARGET" "echo ready" >/dev/null 2>&1; do
  kill -0 "$QEMU_PID" 2>/dev/null || die "QEMU exited early. See $WORK/logs/qemu.log"
  [[ $SECONDS -lt $deadline ]] || die "SSH did not become ready in 3600s."
  sleep 10
done

echo "Packing the working tree..."
rm -f "$ARCHIVE"
tar -czf "$ARCHIVE" -C "$ROOT" \
  --exclude=.git --exclude=artifacts --exclude='*/bin' --exclude='*/obj' \
  --exclude=.vs --exclude=TestResults .
cp "$ROOT/scripts/windows-vm/Invoke-UiSmoke.ps1" "$RUNNER"

echo "Uploading repository and guest runner..."
scp "${SCP_OPTS[@]}" "$ARCHIVE" "$TARGET:C:/pgc-repo.tgz"
scp "${SCP_OPTS[@]}" "$RUNNER" "$TARGET:C:/pgc-invoke.ps1"

echo "Running the WPF smoke suite in the guest..."
set +e
ssh "${SSH_OPTS[@]}" "$TARGET" \
  "powershell -NoProfile -ExecutionPolicy Bypass -File C:\\pgc-invoke.ps1" 2>&1 \
  | tee "$WORK/logs/smoke.log"
SSH_STATUS=${PIPESTATUS[0]}
set -e

rm -rf "$WORK/results"
mkdir -p "$WORK/results"
scp -r "${SCP_OPTS[@]}" "$TARGET:C:/pgc/results/." "$WORK/results/" >/dev/null 2>&1 || true

echo
echo "Smoke results copied to $WORK/results"
(cd "$WORK/results" && find . -type f -print)

if [[ "$SSH_STATUS" -ne 0 ]]; then
  echo "Smoke suite failed (ssh exit $SSH_STATUS). See $WORK/results and $WORK/logs." >&2
  exit "$SSH_STATUS"
fi

echo "Smoke suite passed."
