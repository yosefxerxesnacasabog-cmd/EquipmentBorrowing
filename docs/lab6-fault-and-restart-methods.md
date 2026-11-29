# Lab 6 fault, client-double and restart methods

All persistence claims use disposable `lab6_<GUID>` PostgreSQL databases created
by the existing Scenario fixture. Failure mechanisms are never installed in the
ordinary application database. No production fault-injection API is added.

## Direct constraints and stale data

`DatabaseProbe.RejectedAsync` opens a new real Npgsql connection, executes one
deliberately rejected statement, disposes it, then compares another independent
snapshot with the original. Assertions include SQLSTATE and the specific unique,
foreign-key or check-constraint name, plus unchanged application rows. It does
not equate a service rejection with a PostgreSQL constraint check.

E05 uses a second independent WebApplicationFactory/client on the same scenario
database to issue an item after the first client observed it available. Both
stale single and batch requests must return 409. The directly attempted second
active loan must also fail at `IX_Borrowings_ActiveEquipment`. Fresh state must
retain exactly one active holder and leave the other requested item available.

## Known rollback after a real write

`DatabaseProbe.InstallSecondInsertFaultAsync` installs a temporary trigger and
nontransactional sequence. The first loan INSERT for Dani proceeds. The second
increments the sequence, checks that the first loan is visible **inside the same
transaction**, increments again, then raises a controlled exception. A value of
3 proves the first INSERT had been observed before the failure. The API must
return safe 500; an independent connection must see exactly the original
Students/Equipment/Borrowings rows. Trigger, function and sequence are removed
in `finally`, followed by normal scenario database disposal.

The sequence intentionally survives rollback; sequence gaps are not partial
application rows. E04 asserts its value explicitly. E07b reuses the fault to
exercise the actual desktop transport's received-server-error behavior. The
internal failure marker and implementation/credential details must not appear
in the client response.

## Client transport mechanisms and limits

The integration project compile-links the actual desktop `ApiTransport.cs` so
the tests execute that production implementation. It does not reimplement the
client or reference Avalonia merely to test HTTP behavior.

- E07a: a controlled handler throws HttpRequestException before returning any
  response. Assertions check connection feedback, one attempt and no HTTP status.
  This proves client behavior, not a real network outage or database rollback.
- E07b: a handler forwards to the actual ASP.NET Core pipeline and PostgreSQL
  fault, then returns its real 500 response to ApiTransport. Assertions distinguish
  a received server failure from an unknown mutation outcome or unreachable host.
  Fresh database snapshots verify no partial application changes.
- E07c: two independent cases simulate loss before forwarding and loss after a
  real API write has committed. In both, the desktop receives no acknowledgement,
  reports Unknown, sends no automatic retry and blocks another mutation. A fresh
  PostgreSQL read verifies the actual state before further action. A successful
  history read must reflect zero or one saved loan respectively. Only after
  verified non-commit does the test make a deliberate staff-directed retry; a
  confirmed commit is not retried. Final state is exactly one valid checkout.

Acknowledgement loss is simulated; these tests do not claim a physically severed
PostgreSQL commit acknowledgement. The actual API/database writes and independent
readback in each case establish the persisted state, while the handler establishes
the client's uncertainty and retry behavior. Actual UI feedback is separately
recorded in [supervised manual acceptance](lab6-manual-acceptance.md).

## Actual API process restart (TC6-E08)

The xUnit scenario creates a unique student and equipment, issues and returns
the item through the real in-process API and asserts identity, values, foreign
keys and return state through newly created/disposed EF contexts and independent
Npgsql snapshots. No original tracked context supplies the expected readback.

`ApiProcess.StartAsync` then launches the built production API DLL in a separate
`dotnet` process on an OS-assigned loopback port (`127.0.0.1:0`). Only that child
receives the scenario connection string. The harness waits for Kestrel readiness,
captures its PID/address, and retrieves the saved borrowing over real TCP HTTP.
It terminates that owned process, waits for exit, starts a new process and asserts
different PIDs. New GETs retrieve student, equipment, loan and history and compare
them with both pre-stop values and fresh PostgreSQL state. Both owned processes
are stopped on disposal before scenario cleanup drops the generated database.

The fixed date D applies to mutations made in the controlled test host. Separate
production processes perform reads only, so no clock override is needed there.
The database itself is not restarted, and no machine clock or system service is
changed. This is actual API process restart evidence, not a new TestServer called
a restart. Build the solution before using `dotnet test --no-build`; the harness
locates `src/EquipmentBorrowing.Api/bin/<configuration>/net10.0/EquipmentBorrowing.Api.dll`.

## Evidence handling

Raw TRX and detailed server diagnostics stay locally in ignored `TestResults/`.
Published execution artifacts export `CAPTURE`, `DATABASE`, `TRANSPORT` and
`PROCESS` events, containing fictitious request/response data, fresh row snapshots,
SQLSTATE/constraint names, probe values, retry counts and process lifecycle events.
No connection string, password or raw exception stack is needed as public evidence.
The [consolidated execution record](lab6-execution-record.md) supplies actual
outcomes; descriptions of a mechanism alone are not passing execution evidence.
