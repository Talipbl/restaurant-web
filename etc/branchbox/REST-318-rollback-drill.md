# REST-318 — Clean Windows rollback and interruption drill

## Execution status

- Date: 2026-09-05
- Repository branch: `REST-318`
- Status: **Not executed on a clean VM**
- Blocker: Hyper-V is installed on the development host, but both the normal and elevated
  inventory checks were rejected because the current account is not authorized by the host's
  Hyper-V policy. No VirtualBox or VMware CLI is installed.
- Evidence available from this host: updater unit/integration tests and self-contained publish
  checks are recorded in the final REST-318 implementation verification; they are not a substitute
  for the clean-VM acceptance test.

Local publish evidence (`win-x64`, version `9.9.9`, 2026-09-05):

| Component | Result | Uncompressed size | Runtime files checked |
|---|---|---:|---|
| BranchBox | Pass | 166.0 MB | executable, `hostfxr.dll`, `hostpolicy.dll`, `coreclr.dll` |
| Updater | Pass | 87.5 MB | executable, `hostfxr.dll`, `hostpolicy.dll`, `coreclr.dll` |
| Bootstrapper | Pass | 78.9 MB | executable, `hostfxr.dll`, `hostpolicy.dll`, `coreclr.dll` |

Local automated evidence (2026-09-05):

- updater tests: 41 passed, 0 failed (including all five persisted update phases, manual rollback
  re-entry and rollback health failure);
- bootstrapper maintenance-guard tests: 1 passed, 0 failed;
- `dotnet build Restaurant.Web.slnx --no-restore`: 0 errors;
- uninstall preservation fixture: passed; replaceable artifacts were removed and sentinels under
  `data`, `config`, `identity`, `backups` and `logs` remained.

Do not change this status to passed without attaching the command output and observations described
below.

## Preconditions

1. Use a clean, supported Windows VM with SQL Server access and no system-wide .NET runtime.
2. Confirm `Get-Command dotnet -ErrorAction SilentlyContinue` returns no command.
3. Prepare signed packages `N` and `N+1`; `N+1` must list `N`'s schema in
   `rollbackSchemaVersions` when the schema changes.
4. Take a VM checkpoint before installing `N`. Restore that checkpoint before every matrix row.
5. Use the same explicit health URL for install, apply and rollback.

## Happy-path drill: N → N+1 → N

From an elevated PowerShell prompt inside the VM:

```powershell
./etc/branchbox/install-service.ps1 `
  -DistributionPath C:\drill\distribution-N `
  -InstallRoot C:\ProgramData\Restaurant\BranchBox `
  -PackagePath C:\drill\Restaurant.BranchBox-N-win-x64.zip `
  -ConfigurationPath C:\drill\appsettings.json `
  -SigningKeyPath C:\drill\production-2026.pem `
  -HealthUrl https://127.0.0.1:8443/health

$updater = "C:\ProgramData\Restaurant\BranchBox\tools\updater\Restaurant.BranchBox.Updater.exe"
& $updater apply --package C:\drill\Restaurant.BranchBox-N+1-win-x64.zip `
  --root C:\ProgramData\Restaurant\BranchBox `
  --health-url https://127.0.0.1:8443/health
& $updater rollback --root C:\ProgramData\Restaurant\BranchBox `
  --health-url https://127.0.0.1:8443/health
```

Record for both transitions:

- process exit code;
- `active-release.json` version;
- `state/update-state.json` update and rollback phases;
- health response;
- schema migration identifier;
- one pre-existing order or other persistent sentinel proving data survived;
- Windows service state and Event Log errors.

## Interruption matrix

Run every row once with updater process termination and once with a hard VM power-off. Start the
apply command with `--pause-after-phase <Phase>`. Wait until
`state/drill-ready-<Phase>.json` exists before injecting the failure.

| Persisted phase | Maintenance marker expected | Active release expected | Recovery command |
|---|---:|---|---|
| `Verified` | No | `N` | repeat identical `apply` |
| `Staged` | No | `N` | repeat identical `apply` |
| `BackedUp` | Yes | `N` | repeat identical `apply` |
| `Migrated` | Yes | `N` | repeat identical `apply` |
| `Activated` | Yes | `N+1` | repeat identical `apply` |

For process termination, use a second elevated shell:

```powershell
Stop-Process -Name Restaurant.BranchBox.Updater -Force
```

For power loss, turn the VM off from the hypervisor without guest shutdown. After reboot, prove
that the bootstrapper does not launch a release while `update-maintenance.json` exists, then repeat
the exact apply command without `--pause-after-phase`.

Each row passes only when:

1. a release/schema mismatch is never started;
2. repeated apply reaches `Healthy` without a second backup or migration for already persisted
   phases;
3. `update-maintenance.json` is removed only after safe activation;
4. the service and health endpoint recover;
5. persistent data, config and identity remain unchanged.

## Uninstall preservation check

After the update drill, place unique sentinel files under `data`, `config`, `identity`, `backups`
and `logs`, then run:

```powershell
./etc/branchbox/uninstall-service.ps1 `
  -InstallRoot C:\ProgramData\Restaurant\BranchBox `
  -RemoveApplicationFiles
```

`releases`, `tools`, `state` and `active-release.json` must be absent. All five persistent
directories and their sentinel files must remain. Reinstall `N` and verify the preserved identity
and data are reused.

## Result table

| Scenario | Timestamp | Result | Evidence / observation |
|---|---|---|---|
| No-runtime install of `N` | — | Not run | Hyper-V authorization blocker |
| `N → N+1 → N` | — | Not run | Hyper-V authorization blocker |
| Kill after `Verified` | — | Not run | Hyper-V authorization blocker |
| Kill after `Staged` | — | Not run | Hyper-V authorization blocker |
| Kill after `BackedUp` | — | Not run | Hyper-V authorization blocker |
| Kill after `Migrated` | — | Not run | Hyper-V authorization blocker |
| Kill after `Activated` | — | Not run | Hyper-V authorization blocker |
| Power-off after `Verified` | — | Not run | Hyper-V authorization blocker |
| Power-off after `Staged` | — | Not run | Hyper-V authorization blocker |
| Power-off after `BackedUp` | — | Not run | Hyper-V authorization blocker |
| Power-off after `Migrated` | — | Not run | Hyper-V authorization blocker |
| Power-off after `Activated` | — | Not run | Hyper-V authorization blocker |
| Uninstall preservation | — | Not run | Hyper-V authorization blocker |
