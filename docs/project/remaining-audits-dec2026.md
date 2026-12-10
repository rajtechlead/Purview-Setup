# Remaining audits — December 2026

**Checked:** 9 December 2026 on Linux .NET 10.0.404. **Scope:** the five audits the December 2026
master prompt lists after the lifecycle work: PowerShell invocation, SQLite lifetime and key
lifecycle, the composition root, dependencies, and secret redaction.

Each section states what was checked, what was found, what was fixed, and what remains unverified.
No Windows host, tenant or live service was available, so nothing here is a live-run claim.

## 1. PowerShell invocation

**Checked:** `PowerShellRunner`, `CompliancePowerShellCollector`, `BoundedText`,
`PowerShellDeploymentExecutor`, `ChangeExecutor.BuildScript`.

| Control | Finding |
| --- | --- |
| Fixed host path | Both callers launch `%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe` by absolute path, so a writable `PATH` entry cannot substitute a host. |
| Argument handling | Every switch and value is its own `ArgumentList` entry. The collector passes the client id, thumbprint, domain and output path as separate arguments to a fixed script path; the runner pipes the script on stdin. No command line is concatenated. |
| Execution policy | No `-ExecutionPolicy Bypass`. The runner's stdin commands and the collector's `-File` script both obey the machine policy. |
| Input validation | The collector refuses unless the client id parses as a GUID, the thumbprint is 40 or 64 hex digits, and the domain matches a bounded regex, is at most 253 characters and contains no `..`. |
| Bounded output | `BoundedText` caps each stream (1 MiB runner, 64 KiB collector), keeps draining past the cap and appends a truncation marker, so a chatty child cannot block on a full pipe. |
| Timeout and cancellation | 10-minute runner and 5-minute collector timeouts; a timeout or caller cancellation kills the whole process tree. |
| Cleanup | The collector deletes its JSON output file in `finally`; the script file contains no secret. |
| Secret material | The deployment script reads the app id, thumbprint and organisation from environment variables (`$env:PGC_*`), never from the script text, and no `Invoke-Expression` exists. |

**Fixed.** On caller cancellation the runner threw before the two stream readers finished. The
process was then disposed under them, so a reader could fault as an unobserved task. Both readers
are now observed before the process is disposed, and the captured output is kept on a timeout.

**Residual.** The runner now has three Windows-only smoke facts (TE-199) for the normal, timeout and
cancellation paths, but they have not executed yet, so the runner still has no executed test. Neither
script was executed here, so the cmdlet behaviour remains unverified until an owner run.

## 2. SQLite lifetime and key lifecycle

**Checked:** `SqliteStore`, `SecretProtection`, `BackupService`, `StoreCopier`, the installer
definition.

| Control | Finding |
| --- | --- |
| One store | A single `SqliteStore` implements every persistence port and is shared by the workspace, settings and the view models. No second handle opens the same file. |
| Connections | Private, unpooled connections that close deterministically, so a database file can be moved or deleted after the using scope. |
| Journal | `PRAGMA journal_mode=WAL` and `foreign_keys=ON` at initialisation. |
| Key lifecycle | A random 32-byte key per data directory, protected by DPAPI and stored beside the database. A key file that is not protected is refused; a key that cannot be unprotected for the current profile is refused. Non-Windows hosts fail closed instead of writing a secret. |
| Plaintext migration | A database with the plaintext header is copied into an encrypted file through `ATTACH`, its `-wal` and `-shm` sidecars are removed, and `File.Replace` swaps it in with a plaintext backup that is deleted on success. The temporary files are removed in `finally`. |
| Backup and restore | Backups are encrypted rows in the same store plus an object export; restore is a reviewed manual checklist. There is no automated restore, which `DEP-03` records. |
| Uninstall | The installer removes only its own install directory. `%LOCALAPPDATA%\PurviewGovernanceCopilot` is never deleted, so settings, keys and history survive an uninstall. |

**Fixed.** The key file was written in place, so a crash mid-write could leave a partial key and make
the database unreadable. It is now written to `purviewcopilot.key.tmp` and moved into place.

**Residual.** The store is not disposed at application exit; the process exit closes the handles.
There is no test for a crash during the key write, and no WAL checkpoint is forced on close.

## 3. Composition root

**Checked:** `AppServices.Create`, `App.OnStartup`, the service `Program.cs`.

- **One store, one HTTP client.** `AppServices.Create` builds one `SqliteStore` and passes it to every
  port, and one `HttpClient` to the Graph, mail, alert and AI adapters. There is no container and no
  second store.
- **No startup network call.** `Create` constructs clients and reads local settings only. The first
  tenant call happens when the operator runs an assessment or a connection check.
- **Startup failures are visible.** `OnStartup` is async, awaits the settings load and the shell
  initialisation, and reports a failure instead of discarding the task.
- **Service root.** One `IDbContextFactory`, one singleton store, authentication that fails closed
  when `AzureAd:Authority` or `AzureAd:Audience` is missing, and HTTPS enforced unless explicitly
  relaxed for a lab.

**Residual.** The desktop `HttpClient` and store live for the process lifetime by design and are not
disposed on shutdown. That is acceptable for a desktop process but is recorded rather than claimed as
clean.

## 4. Dependencies

**Checked:** `dotnet list PurviewGovernanceCopilot.sln package --vulnerable --include-transitive`
on 9 December 2026.

**Finding.** No vulnerable package in any of the nine projects, direct or transitive. Versions are
pinned exactly and `DependencyScanTests` fails the build on an advisory or a floating version.

**Runtime packages, all pinned:** `Azure.Identity` 1.13.1, `Azure.Identity.Broker` 1.2.0 (added for the
Windows broker sign-in in `IDN-01`; used only on Windows), `Microsoft.Data.Sqlite.Core` 10.0.15, `Microsoft.Bcl.Cryptography` 10.0.16 (pinned direct after
CVE-2026-128145 / GHSA-jhxf-6qff-p2jg, published 2026-12-08, affected 10.0.0 to 10.0.15),
`SQLite3MC.PCLRaw.bundle` 2.7.1, `Microsoft.Graph` 6.12.0, `Microsoft.EntityFrameworkCore`,
`Microsoft.EntityFrameworkCore.Sqlite.Core`, `Microsoft.EntityFrameworkCore.SqlServer`,
`Microsoft.AspNetCore.Authentication.JwtBearer`, `Microsoft.Extensions.Hosting.WindowsServices`.

**Residual.** The result depends on the NuGet advisory feed at the time of the scan. There is no
continuous scan while Actions stay disabled, and no licence or SBOM diffing.

## 5. Secret redaction

**Checked:** audit writes, approval tokens, generated scripts, AI prompt handling, service logs.

| Control | Finding |
| --- | --- |
| Approval tokens | The invitation token is mailed once and stored only as a SHA-256 hash. The decision token is derived from that hash plus the invitation and plan ids, compared in fixed time, and never written to the audit log. |
| Audit content | Audit details carry actors, plan ids, plan hashes, stages and counts. No token, certificate password or client secret is written. |
| Generated scripts | The deployment script reads credentials from environment variables; the collector script receives the thumbprint as an argument and writes only counts and warnings. |
| AI prompts | The prompt is sanitized before egress, blocked prompts are audited with match counts only, and the provider receives the sanitized text. |
| Service logs | The unhandled-exception path logs the exception; client responses carry a generic message for 5xx. |

**Fixed.** The bootstrap-administrator warning logged the tenant id and the administrator's UPN. It
now states that a bootstrap administrator was granted the role, without either value.

**Residual.** An approver's free-text comment is stored verbatim in the audit detail by design. A 5xx
log entry can contain tenant identifiers from the exception message. The CLI prints the tenant id to
the local console for the operator.

## What this does not prove

- No Windows host, so the PowerShell runner and the WPF startup path were not executed.
- No tenant, so no live Graph, mail or compliance call was made.
- No crash or power-loss test for the SQLite key write or the plaintext migration.
- No continuous dependency scan while Actions stay disabled.
