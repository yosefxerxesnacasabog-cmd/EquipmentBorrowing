# Lab 6 supervised manual acceptance

## Execution and status

**MA6-01: Passed. MA6-02: Passed.**

Observer: Yosef Xerxes S. Nacasabog. Date: November 29, 2026 (Asia/Manila).
The student personally operated and observed the desktop, confirming each step
through this chat and supplying a targeted screenshot. No UI input was automated.
The [harness](../scripts/lab6/README.md) prepared a disposable PostgreSQL fixture
with D=2026-11-10, hosted the API and controlled proxy, and captured machine data.
It did not infer manual success from HTTP responses. The desktop was launched
without any database connection configuration.

## MA6-01 - responsiveness, failures and recovery

| Step | Expected | Actual student/machine observation | Result |
| --- | --- | --- | --- |
| Delayed response | Loading visible; window responds during wait; records return | Asked to use Equipment -> Refresh/retry and move/resize during the eight-second wait. Student replied "yes" to all three observations. Proxy captured successful equipment requests after approximately 8 seconds. | Passed |
| API stopped | Clear connection error with no HTTP response | Student replied "yes" after Refresh displayed understandable connection-error feedback. Actual API process stopped; proxy closed desktop request without returning HTTP status. | Passed |
| API reachable, DB invalid | Safe server error distinct from unreachable API | Student screenshot reads "The server could not load records from the database. Try again later." Captured desktop GET returned 500. [Screenshot](evidence/lab6/MA6-01-server-error.png). | Passed |
| Recovery | Refresh restores data and removes error | After working configuration restored, student replied "yep" confirming records returned and error disappeared. Desktop GET returned 200. | Passed |
| Read-only database safety | No unintended writes | Fresh pre-update snapshot equals initial fixture. The final snapshot differs only by the separately requested descriptive Camera edit for MA6-02. | Passed |

No UI defect, correction or failed manual retest was observed. The controlled
outage and database error are expected test conditions, not undisclosed defects.

## MA6-02 - independent API and cross-client synchronization

| Step | Expected | Actual observation | Result |
| --- | --- | --- | --- |
| API alone | Requests work with no desktop process | Equipment, students and OpenAPI returned 200 before desktop launch. Artifact explicitly records desktopNotStartedYet. | Passed |
| OpenAPI consistency | Machine contract matches routes, fields and statuses | Two dedicated checks and the full 60-test regression passed. Served JSON equals checked-in OpenAPI, and 16 real registered method/route pairs match the required catalog. Actual request/response schema assertions remained enabled. | Passed |
| Independent HTTP edit | One saved change appears in fresh PostgreSQL | Separate client PUT EQ-001 name to Camera - Independent HTTP and description to MA6-02 cross-client update. HTTP 200; fresh snapshot confirms exactly those descriptive changes. Availability remains false and original loans unchanged. | Passed |
| Desktop refresh | New external values visibly appear | After Refresh/retry, student replied "yes'" confirming both exact name and description. Actual desktop GET 200 includes those fields. | Passed |
| HTTP-only architecture | Desktop uses API rather than persistence | Desktop csproj references Application only. App registers HttpClient and HTTP repositories. Source scan found no DbContext, EF Core, Npgsql or SqlConnection usage in desktop source. Launch environment removed DB configuration. | Passed |

Source references: [desktop project](../src/EquipmentBorrowing.Desktop/EquipmentBorrowing.Desktop.csproj),
[App composition](../src/EquipmentBorrowing.Desktop/App.axaml.cs),
[HTTP repositories](../src/EquipmentBorrowing.Desktop/Api/HttpRepositories.cs),
[async catalog ViewModel](../src/EquipmentBorrowing.Desktop/ViewModels/EquipmentViewModel.cs),
[API composition](../src/EquipmentBorrowing.Api/Program.cs).

## Evidence and cleanup

- [Student confirmations and final verification](evidence/lab6/phase5-observations.json).
- [Actual manual-environment HTTP/process/database events](evidence/lab6/phase5-manual-api.json).
- [OpenAPI and full regression outcomes](evidence/lab6/phase5-results.json).
- The screenshot above supplements the wire/database evidence; it does not replace it.

Final fresh database read matched the initial fixture plus only the intended
Camera name/description update. The harness closed its own desktop and API,
dropped its generated database and exited successfully. The disposable local
PostgreSQL cluster was then stopped. No shared database was interrupted.

These observations prove the performed steps in this environment, not all UI
paths or performance under load. Controlled delay/failure is introduced by the
test-only proxy. The production application has no test control routes. Raw logs
stay in ignored TestResults; public captures contain fictitious fixture data.
