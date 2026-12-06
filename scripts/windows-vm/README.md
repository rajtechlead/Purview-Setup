# Windows UI smoke harness (TCG)

Runs the Windows-only WPF suite (`tests/PurviewCopilot.UI.SmokeTests`) inside a
software-emulated Windows VM. It uses QEMU with `-accel tcg`, so it needs no
`/dev/kvm`, no GPU and no interactive desktop. It never enables or dispatches a
GitHub Actions workflow.

The coding sandbox cannot run this: it is gVisor, has no QEMU and cannot install
one. Run the harness on a Linux host with QEMU installed.

## What the harness does

1. Boots a prepared Windows qcow2 through a reusable overlay, forcing TCG.
2. Waits for OpenSSH over a host-only forwarded port.
3. Packs the current working tree and uploads it over SSH.
4. Installs the .NET 10 SDK in the guest if it is missing.
5. Restores, builds in Release and runs the smoke project, writing a TRX file.
6. Copies results back to `artifacts/windows-vm/results/` and shuts the VM down.

## Prerequisites

- `qemu-system-x86_64`, `qemu-img`, `ssh`, `scp`, `tar`, `iconv`, `base64`, `realpath`.
- A Windows image with Desktop Experience and OpenSSH Server. Windows Server
  2022/2025 Evaluation is the simplest choice because it needs no TPM.
- The launcher boots through SeaBIOS (`-machine pc`), so install the guest in
  BIOS/legacy mode. UEFI/TPM images such as a default Windows 11 install are not
  booted by this script.
- An SSH key for the guest account. Password prompts are disabled
  (`BatchMode=yes`).

## Prepare the image once

Install Windows in QEMU (KVM may be used for this one-time build; the harness
still forces TCG when it runs), then inside the guest:

```powershell
Add-WindowsCapability -Online -Name OpenSSH.Server~~~~0.0.1.0
Set-Service sshd -StartupType Automatic
Start-Service sshd
New-NetFirewallRule -Name OpenSSH-Server-In-TCP -DisplayName 'OpenSSH Server' `
  -Enabled True -Direction Inbound -Protocol TCP -Action Allow -LocalPort 22
```

For an administrator account, put the host public key in
`C:\ProgramData\ssh\administrators_authorized_keys` and restrict the ACL to
Administrators and SYSTEM. For a normal user, use
`C:\Users\<user>\.ssh\authorized_keys`. Verify from the host that
`ssh -p 2222 <user>@127.0.0.1 echo ready` works before shutting the guest down.

Shut the guest down cleanly and convert the disk to qcow2:

```bash
qemu-img convert -p -O qcow2 windows.raw windows.qcow2
```

Keep the image and any credentials outside the repository. The harness creates
`artifacts/windows-vm/overlay.qcow2` from it and never writes to the base image.

## Run

```bash
scripts/windows-vm/run-ui-smoke.sh \
  --image /path/to/windows.qcow2 \
  --user Administrator \
  --ssh-key ~/.ssh/pgc_windows
```

Useful options:

- `--fresh` discards the overlay and reinstalls the .NET SDK next run.
- `--keep-running` leaves the VM up for inspection (host port 2222 by default).
- `--memory 12288 --cpus 6` if the guest is short of memory or slow.
- `--boot-timeout 3600` for the first TCG boot.

The first run is slow: TCG boot and the SDK install can take tens of minutes.
Later runs reuse the overlay and are much faster. Results and logs are under
`artifacts/windows-vm/`; the TRX file is `ui-smoke.trx`, and the guest test
console output is saved to `logs/smoke.log`.

## TCG limitations

- Timing and performance are not representative of a native Windows runner.
  Do not use this harness for performance claims.
- Windows may take several minutes to reach SSH; keep the default timeout for a
  first run.
- The suite lays out and renders controls off-screen, so no interactive desktop
  is required, but the guest must have Desktop Experience installed.
- This is local evidence only. The GitHub `ui-smoke` workflow stays manually
  disabled and must not be enabled without the owner's approval.
