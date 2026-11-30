# Lab 6 cumulative submission audit

Audited November 29, 2026 (Asia/Manila). Implementation/evidence baseline:
`127511bb9a6a16759969a1781d175ee2d985b9a0` (Phase 5). The final review commit
changes documentation only and preserves the exact tested implementation.
The [machine-readable audit](evidence/lab6/final-deliverable-audit.json) records
the checks against actual source, executions, observations and Git history.

| Required deliverable | Verified repository content / evidence | Audit |
| --- | --- | --- |
| Continued cumulative source | API, Avalonia, Application/Domain and Infrastructure under `src/`; original solution/history retained | Present |
| Working xUnit projects | [Integration project](../tests/EquipmentBorrowing.IntegrationTests/EquipmentBorrowing.IntegrationTests.csproj) and [legacy project](../tests/EquipmentBorrowing.Tests/EquipmentBorrowing.Tests.csproj) in the solution | Present; actual execution recorded |
| All 22 automated objectives | TC6-U01-U09/U12-U16 and TC6-E01-E08 have Scenario traits, enabled assertions and actual passing executions | Passed; [traceability](lab6-traceability.md) |
| All 14 UCs / 16 APIs | UC -> BR -> API -> scenario -> actual methods -> outcome/evidence mappings; all 16 APIs exercised through actual ASP.NET Core HTTP pipeline | Passed |
| Reproducible isolation and deterministic D | Unique generated PostgreSQL database per scenario; migration/reset, D=2026-11-10 UTC+08; API-resolved fixture IDs; fresh independent readback | [Fixture code](../tests/EquipmentBorrowing.IntegrationTests/Fixtures), [setup](../README.md) |
| PostgreSQL uniqueness / constraints / limits | Direct 23505 unique-index, 23503 foreign-key and 23514 check-constraint rejections; exact limit and stale-state cases | [Phase 4 evidence](evidence/lab6/phase4-evidence.json) |
| Rollback after real write | First insert observed inside transaction; second-insert fault, nontransactional probe 3, safe 500, exact original rows on fresh connection | E04 passed; [methods](lab6-fault-and-restart-methods.md) |
| Transport/server/uncertain outcome | No-response client handler, actual reachable API 500 and two simulated acknowledgement-loss outcomes around genuine PostgreSQL state; no blind retry | E07 passed; limitations explicitly disclosed |
| Automated persistence plus actual restart | Fresh disposed EF contexts and Npgsql connections; real production API DLL stop/start with different PIDs and matching TCP HTTP/database readback | E08 passed; [process events](evidence/lab6/phase4-results.json) |
| OpenAPI consistency | Served/checked-in JSON equality; 16 real endpoint method/route pairs; required/nullable fields, statuses, headers, enums and actual exchange schema assertions | Two dedicated tests passed; [latest results](evidence/lab6/phase5-results.json) |
| MA6-01 | Student observed delayed loading/responsiveness, unreachable API, distinct safe server failure and recovery; fresh readback shows no unintended writes | [Completed manual record](lab6-manual-acceptance.md), [screenshot](evidence/lab6/MA6-01-server-error.png) |
| MA6-02 | API-alone requests, OpenAPI review, separate HTTP edit, student-observed desktop refresh and HTTP-only dependency review | [Student confirmations](evidence/lab6/phase5-observations.json), [actual HTTP/DB captures](evidence/lab6/phase5-manual-api.json) |
| Concise execution / diagnosis / correction / retest | One chronological execution record; initial infrastructure abort and test-compilation corrections disclosed; no disabled tests used as passes | [Consolidated record](lab6-execution-record.md) |
| Regression | 53 integration executions plus seven legacy tests; 60 passed, zero failed/skipped | Actual TRX-derived [summary](evidence/lab6/phase5-results.json) |
| README and reproducible environment | .NET/PostgreSQL prerequisites, private environment variables, test commands, fixed fixtures, actual restart and supervised manual reproduction | [README](../README.md), [manual tool guide](../scripts/lab6/README.md) |
| Authentic Lab 5 baseline | `lab5-submitted` = `bd9b44b06d430892ddc04833202f875be3d5a602`; original source/migrations/history preserved | [Baseline record](lab6-baseline-and-plan.md) |
| Final revision reference | `lab6-submitted` identifies the completed reviewed commit; resolve its immutable SHA with `git rev-parse 'lab6-submitted^{commit}'` | Verify the published Git ref after final commit/tag push |

## Evidence limits and integrity

- The latest 60-test run and desktop walkthrough were performed on Xerxes's PC.
  The partner's final documentation review is not described as another test run.
- The original seven in-memory unit tests support only their legacy service scope.
  PostgreSQL and HTTP claims use the integration tests and independent readback.
- E07 acknowledgement loss is simulated. Real API writes/fresh PostgreSQL reads
  separately prove the actual state; the test does not claim a physically severed
  database commit acknowledgement.
- The schema helper validates the OpenAPI vocabulary used here; it is not a
  general-purpose standards conformance validator. UI observations cover the
  performed steps, not exhaustive UI automation or a performance benchmark.
- Generated manual data was dropped and owned services stopped. Captured snapshots
  contain fictitious fixture records. Credentials, raw TRX and private diagnostics
  remain outside tracked source. One targeted Lab 6 screenshot supplements the
  compact HTTP/database/text records.
- Source, assertions and fixtures are unchanged by the final documentation review,
  so the actual prior execution evidence applies without inventing another run.

## Submission and revision verification

Publish the reviewed final commit on `lab6` and create `lab6-submitted` on that
same commit. Preserve `lab5-submitted`. Inspect the repository's tag and history
to resolve the final SHA; the reviewed commit's own contents cannot embed its own
hash without changing that hash. Use the final tag URL for both submissions.

Each partner submits individually. Each submission privately identifies both
partners' full names and student IDs. Both partners must understand and be able
to explain the submitted implementation and verification. The handout specifies
no fixed commit count, coverage percentage or exact xUnit-method count.
