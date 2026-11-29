# Supervised manual acceptance environment

This harness prepares MA6-01/02. It starts services and records machine evidence;
it does **not** click, type, move windows, or infer a manual pass from HTTP output.
The student must personally observe and report the desktop behavior.

Prerequisites: built solution (.NET 10), Python 3 standard library, PostgreSQL
running, `psql`, and EF tool 10.0.12. Use a dedicated local test role with CREATEDB.
Set `PGHOST`, `PGPORT`, `PGUSER`, `PGDATABASE=postgres`, and optional `PGPASSWORD`
locally; never commit credentials. This uses a new `lab6_<GUID>` database and
applies the preserved migration, then the fixed D=2026-11-10 controlled fixture.

```powershell
dotnet build EquipmentBorrowing.slnx
python scripts/lab6/manual_acceptance.py
```

If tools are not on PATH, pass `--psql 'FULL_PATH_TO_PSQL.exe'` and optionally
`--ef-tool 'FULL_PATH_TO_DOTNET-EF.exe'`. For a Release build pass
`--configuration Release`. The API gets a dynamic loopback port. A test-only
proxy uses port 5186; change with `--proxy-port` if another application owns it.
The production app gains no test routes or fault switches.

Before desktop launch, the harness makes independent equipment/students/OpenAPI
requests with no desktop running. It compares served/checked-in OpenAPI. It then
opens the actual desktop with only the API URL; database configuration is removed
from that process's environment. Internal logs remain under ignored `TestResults/`.

In a separate PowerShell from the repository root, set the control path:

```powershell
$control = Join-Path $PWD 'TestResults/phase5-manual-control.txt'
```

Use these commands one at a time while personally checking the UI. Wait for the
test terminal to print `CONTROL ...` before the next observation:

| Command | Student action and observation |
| --- | --- |
| `Set-Content $control 'delay'` | Equipment -> Refresh/retry. Observe Loading during the eight-second delay. Move/resize the window or interact with navigation to check responsiveness, then wait for records to load. |
| `Set-Content $control 'stop'` | Refresh/retry. Observe an understandable unreachable-API message. The proxy closes without an HTTP status, rather than fabricating a 500. |
| `Set-Content $control 'failure'` | Refresh/retry. The API is running with an invalid disposable database address; observe the safe received-server-error feedback, distinct from unreachable API. |
| `Set-Content $control 'recover'` | Refresh/retry. Verify seed records return and the screen remains usable. |
| `Set-Content $control 'update'` | Leave Equipment showing its current data. A separate HTTP client edits EQ-001 to `Camera - Independent HTTP`. Click Refresh/retry; verify that exact name and description appear. |
| `Set-Content $control 'finish'` | Only after observations are recorded. Fresh database state must contain only the intended EQ-001 descriptive change. Harness closes its own app/API and drops its generated database. |

`normal` disables delay without a process change. `recover` also disables delay.
Do not perform unrelated mutations in this observation fixture. The harness
must finish successfully to record cleanup/no unintended writes. If interrupted,
check for a leftover generated test database before manual cleanup; never delete
arbitrary databases. The script's own deletion accepts only its generated name.

Machine captures go to `docs/evidence/lab6/phase5-manual-api.json`, including actual
delay timings, desktop request statuses/bodies, API lifecycle, separate-client
update and fresh database reads. That artifact does not infer manual success.
Put the student's actual observations, date and outcome in
`docs/lab6-manual-acceptance.md`; machine responses alone do not establish UI
responsiveness or visual refresh. A few targeted screenshots may supplement the
record; dozens are unnecessary.
