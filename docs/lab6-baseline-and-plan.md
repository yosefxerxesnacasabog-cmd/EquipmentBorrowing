# Lab 6 baseline and phased verification

## Authentic starting point

Lab 6 starts from the published `lab5-submitted` tag at
`bd9b44b06d430892ddc04833202f875be3d5a602` (`Add partner names and BSIT-3Cx
section to README`). Before creating branch `lab6`, `git ls-remote` confirmed
that the remote master and tag both pointed to that SHA. Existing commits,
migrations, source and Lab 5 evidence are preserved. No historical tag is moved
for Lab 6. The completed revision is the commit targeted by `lab6-submitted`:
resolve it with `git rev-parse 'lab6-submitted^{commit}'` and inspect with
`git show --no-patch lab6-submitted`. This avoids inventing a historical snapshot
or embedding a circular hash in the commit that contains this record.

## Six planned commits

| Phase | Work | Status |
| --- | --- | --- |
| 1 | xUnit HTTP/PostgreSQL test infrastructure, fixed clock and isolated fixtures | Complete: 3 fixture checks and 7 legacy tests passed; [execution](lab6-execution-record.md) |
| 2 | TC6-U01/U02/U12–U16: catalog, availability, registration, editing, eligibility | Complete: seven scenarios passed; full current suite 17/17 passed; [execution](lab6-execution-record.md#phase-2---catalog-and-management) |
| 3 | TC6-U03–U09: checkout, return, histories, queries | Complete: seven additional scenarios passed; full current suite 24/24 passed; [execution](lab6-execution-record.md#phase-3---borrowing-workflows-and-queries) |
| 4 | TC6-E01–E08: edge/failure/constraints/rollback/transport/persistence/restart | Complete: all eight objectives passed (34 parameterized/individual executions); full suite 58/58; [execution](lab6-execution-record.md#phase-4---edge-failure-and-recovery-verification) |
| 5 | MA6-01/02, OpenAPI consistency, defect corrections and regression | Complete: OpenAPI checks and 60/60 regression passed; both supervised manual checks passed with wire/DB evidence and cleanup |
| 6 | Completed traceability, final audit, README and revision reference | Documentation audited; [submission checklist](lab6-submission-checklist.md). Final revision is identified by `lab6-submitted` after review/commit. |

These are meaningful development groups, not a required commit count. A defect
may justify a separate fix. The 22 objectives need enabled identifiable xUnit
assertions; neither this plan nor old Lab 5 green output proves their completion.

## Test infrastructure and scope

`EquipmentBorrowing.IntegrationTests` hosts the real API entry point through
`WebApplicationFactory<Program>`. Routing, binding, middleware and response
serialization execute through ASP.NET Core TestServer. This is an in-process
HTTP pipeline, not a listening TCP server and not an actual API process restart.
The latter is a separate requirement of TC6-E08, now verified by the real-process
harness and [its evidence](evidence/lab6/phase4-results.json). See the
[fault/restart methods](lab6-fault-and-restart-methods.md).

Every `Scenario` creates a uniquely named `lab6_<GUID>` PostgreSQL database,
applies the existing EF migration and inserts the S1–S4/E1–E7 fixture. Each
scenario/subcase starts fresh; no process-global connection variable is changed
by the tests. The test host replaces the context factory with one targeting
only that scenario. Snapshot reads open a new non-pooled PostgreSQL connection.
Reset uses one transaction. Cleanup may drop only its generated database name;
an arbitrary name or the administrator's configured database is never a target.
If setup fails, tests fail clearly rather than skipping or using SQLite/InMemory.
If a test process is forcibly terminated, its `lab6_<GUID>` DB may need manual
cleanup after confirming it is an unused test DB.

Fixed local date **D = 2026-11-10**, at UTC+08, is independent of Windows time.
Fixture dates use D-9/D-1, D-8/D+2/D-2 and D-7/D+2 as specified. Test host injects
a fixed TimeProvider into LendingService and EfBorrowingRepository; production
defaults to TimeProvider.System and still uses workstation local calendar dates.
No public clock-setting route or production environment date override is added.

The original seven legacy unit tests are retained. They exercise older in-memory
service behavior and do not prove PostgreSQL, routing or transactional behavior.
The three Phase 1 infrastructure tests verify migrations/seed relationships,
cross-scenario isolation/reset and fixed-date validation/checkout/return using
fresh persisted state. All 22 automated TC6 objectives are now mapped and passed
through Phase 4; OpenAPI consistency and both supervised MA6 checks passed
in Phase 5. The Phase 6 [audit](lab6-submission-checklist.md) checks the cumulative
deliverables. The final documentation changes do not alter the tested source,
fixtures, schema or test assertions.
