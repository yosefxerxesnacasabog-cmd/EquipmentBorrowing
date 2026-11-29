# Lab 6 execution and diagnostic record

## Phase 1 - infrastructure verification

Execution crossed midnight November 28-29, 2026 (Asia/Manila). Environment:
Windows, .NET SDK 10.0.401/runtime 10.0.12, PostgreSQL 18.6, xUnit 2.9.3,
ASP.NET Core MVC Testing 10.0.12. The disposable local PostgreSQL cluster used
port 55432; test databases were unique per Scenario. No application database
was reset. Fixed local date D = 2026-11-10 at UTC+08.

| Actual implementation | Expected | Observed | Result |
| --- | --- | --- | --- |
| `FixtureVerificationTests.Migrated_fixture_exposes_deterministic_related_records_through_real_pipeline` | Migrations/fixture present; actual HTTP 200, seven items, four students/four loans, related Camera/Ada and exact seed offsets; no row changes | All enabled assertions satisfied | Passed |
| `FixtureVerificationTests.Independent_scenarios_do_not_share_rows_and_reset_restores_the_same_fixture` | Two independent databases; POST in first affects no rows in second; reset restores original first snapshot | All enabled assertions satisfied | Passed |
| `FixtureVerificationTests.Checkout_validation_and_persisted_dates_use_injected_clock_instead_of_machine_date` | Reject due D without writes; accept due D+2 even though machine date differs; checkout/return and fresh PostgreSQL dates equal D | 400 then 201/200; asserted dates/retained returned row through independent connections | Passed |
| Original `BorrowEquipmentServiceTests` (seven methods) | Existing legacy service checks remain green | Seven passed, zero failed | Passed within their in-memory scope |
| Generated database cleanup | No `lab6_<GUID>` databases remain after fixture disposal | Fresh PostgreSQL catalog count: zero | Passed |

Evidence: [sanitized results](evidence/lab6/phase1-results.json), generated from
the actual TRX execution results. Raw TRX stays locally in ignored `TestResults/`
because it contains machine paths. The baseline, commands and fixture scope are
documented in [baseline/plan](lab6-baseline-and-plan.md) and [README](../README.md).

## Diagnostics and limitations

- Initial compilation reported two xUnit analyzer warnings about filtering before
  `Assert.Single`. Corrected to its predicate overload; the execution rebuilt the
  test project and all enabled assertions passed.
- Tool communication was interrupted while waiting for test output. Inspection
  of saved TRX showed both projects had completed successfully (3 + 7 tests).
  Results were recovered from those files; a separate fresh PostgreSQL catalog
  check confirmed cleanup rather than assuming the interrupted tool meant a test
  pass or failure.
- Initial migration-history query on a new database logs an absent-table error
  before EF creates the schema. The migrations and subsequent fixture/HTTP
  assertions completed successfully; this is not classified as an app defect.
- No discovered application defect is claimed in this phase. Clock injection is
  a testability refactor: production defaults remain system-local calendar dates.
- These are fixture checks, not the completed 22 TC6 objectives. TC6-E08 actual
  process restart, TC6-E01-E08 failure scenarios and MA6-01/02 remain Not Run.
  In-process WebApplicationFactory startup is not evidence of process restart.

## Phase 2 - catalog and management

Executed November 29, 2026, Asia/Manila. Same .NET/PostgreSQL environment as
Phase 1; D remains November 10 at UTC+08. A fresh generated database is migrated
and seeded for each scenario, with a reset between the catalog/filter subcases.
No API/desktop host or production business code changes were needed in this phase.

| Scenario / actual method in `CatalogManagementTests` | Expected and observed | Result |
| --- | --- | --- |
| TC6-U01 / `U01_Catalog_matches_all_seeded_ids_names_and_availability_then_empty` | 200 exact seven codes/names/availability, IDs match fresh rows, null descriptions; 200 `[]` after isolated empty setup. GETs preserve database snapshots. | Passed |
| TC6-U02 / `U02_Available_filter_includes_only_E2_E3_E6_E7_then_none` | 200 E2/E3/E6/E7 only, all available, exact IDs match available subset; none-available subcase returns `[]` while full catalog still has seven. | Passed |
| TC6-U12 / `U12_Registration_returns_generated_identity_location_defaults_and_durable_student` | 201 generated ID and correct Location, eligible true and null contact. GET Location 200 matches response. Fresh PostgreSQL has one added ST-500/Eli row; all original rows/tables unchanged. | Passed |
| TC6-U13 / `U13_Search_and_edit_preserve_student_identity_and_active_returned_relationships` | Matching/no-match API-02 searches 200 with S1/`[]`. GET/PUT/GET/history 200; same student ID, edited name/contact, active/returned loan IDs and foreign keys retained. Fresh snapshot changes only S1. | Passed |
| TC6-U14 / `U14_Restriction_blocks_issue_but_allows_return_and_permit_restores_issue` | PATCH 200 restriction with loans/items intact; issue 409 with unchanged rows; restricted return 200 keeps original loan with D return date and Camera available. Permit 200, Laptop issue 201; fresh row relationships/availability and all three retained student history entries verified. | Passed |
| TC6-U15 / `U15_Equipment_registration_has_location_default_and_duplicate_rejection_without_writes` | 201 EQ-008/Scanner, generated ID/Location, available true and null description; GET Location 200. Fresh PostgreSQL adds only that item. Normalized duplicate ` eq-001 ` returns 409 with exact before/after snapshots unchanged. | Passed |
| TC6-U16 / `U16_Equipment_edit_keeps_unavailable_state_and_original_active_relationship` | GET/PUT/GET/history 200, edited Camera name/description, same ID/code, still unavailable. Original active loan/student IDs retained; nested equipment reflects edit. Fresh snapshot changes only E1 descriptive row. | Passed |

Regression execution: **10 integration tests passed** (seven mapped scenarios
plus three infrastructure checks), **seven legacy tests passed**, zero failed
or skipped. Build: zero warnings/errors. Generated database cleanup count: zero.
This is 7 of the 22 required automated scenario objectives, not 17 of 22; the
three infrastructure and seven legacy tests are additional checks.

Evidence: [test outcomes](evidence/lab6/phase2-results.json) and
[33 actual HTTP captures with independent PostgreSQL before/after snapshots](evidence/lab6/phase2-http-evidence.json).
The capture helper asserts HTTP status/content type, safe error shape, Location
for creation, read-only behavior and unchanged state for rejected mutations.
Individual scenarios assert their own expected field values and relationships.
Raw TRX stays in ignored `TestResults/phase2-retest/`.

Diagnostic: the first attempt aborted before test execution because session
network restrictions prevented VSTest's local testhost handshake and PostgreSQL
access. It is recorded as Aborted, not a failing application assertion or a pass.
After network permission was granted, the same compiled code ran successfully.
The two aborted TRX files are retained locally in `TestResults/phase2/`.
No application defect or disabled assertion was required for this correction.

## Phase 3 - borrowing workflows and queries

Executed November 29, 2026 (Asia/Manila), using the same isolated PostgreSQL 18.6
and fixed D = November 10 fixture. All scenarios use the real ASP.NET Core
pipeline. Every GET and mutation has a fresh before/after PostgreSQL snapshot.
API IDs are resolved from the fixture API or fresh related rows, not assumed.

| Scenario / actual method in `BorrowingWorkflowTests` | Expected and observed | Result |
| --- | --- | --- |
| TC6-U03 / `U03_Single_checkout_has_location_correct_dates_relationships_and_atomic_persisted_state` | POST S4/E2 due D+2 returns 201 with generated ID/Location; GET 200 matches. Fresh row has exact student/item references, Active, borrowed D, expected D+2, null actual return; E2 unavailable. Whole snapshot differs only by that new row and E2 availability. | Passed |
| TC6-U04 / `U04_Active_list_has_exact_seeded_loan_ids_students_and_equipment_without_returned_item` | GET status=Active 200 returns exactly E1/E4/E5 loan IDs, Ada/Cara associations and nested fields. Returned E3 excluded; fresh snapshot unchanged. | Passed |
| TC6-U05 / `U05_Return_keeps_original_identity_dates_and_history_and_repeat_is_unchanged_conflict` | Return S1/E1 200 retains original ID/checkout/due dates; Returned/actual D and E1 available. GET same ID 200 matches. Only return fields/availability change; repeat return 409 changes no rows. | Passed |
| TC6-U06 / `U06_Batch_checkout_persists_both_distinct_loans_and_item_states_with_no_other_changes` | Batch S4 E2/E6 returns 201 with two distinct generated IDs and requested relationships/dates. Both fresh rows Active and both items unavailable; whole snapshot preserves all other rows. GET each new loan 200 matches. | Passed |
| TC6-U07 / `U07_Student_history_preserves_active_returned_dates_and_distinguishes_empty_from_missing` | GET S1 200; history has exactly E1 Active/E3 Returned, correct dates, IDs/nested fields. S4 history 200 `[]`; absent student/detail-history both 404. All reads preserve state. | Passed |
| TC6-U08 / `U08_Equipment_histories_keep_exact_associations_and_empty_missing_semantics` | GET E1/E3/E2 details 200; histories show E1 Active/S1, E3 Returned/S1, E2 empty. Exact original relationships/nested data verified against fresh rows. Absent item detail/history 404. No writes. | Passed |
| TC6-U09 / `U09_Search_filters_sorts_combination_reset_and_equal_date_ties_have_exact_membership_order` | Partial mixed-case student name/number/item name, All/Active/Returned, both date sorts asc/desc, combined criteria, clearing parameters and no match all return 200 with exact expected IDs. Tied dates use ascending ID for both directions; GETs preserve all rows. | Passed |

Full regression: **17 integration tests passed** (14 TC6 use-case scenarios and
three infrastructure checks), **seven legacy tests passed**, zero failed/skipped.
This completes 14 of 22 required automated objectives. All 16 API operations now
have actual HTTP captures; full edge-case and OpenAPI consistency checks remain.
Cleanup verified zero generated databases. No business implementation defect was
found or production code changed in this phase.

Evidence: [actual test results and operation coverage](evidence/lab6/phase3-results.json)
and [Phase 3 request/response and PostgreSQL captures](evidence/lab6/phase3-http-evidence.json).
Raw TRX remains in ignored `TestResults/phase3/`. Expected mutation snapshots
allow only the new requested loan(s)/availability, or original loan return fields,
so successful HTTP status alone is not treated as proof of consistent state.

Test-harness adjustment: API-11 returns a batch object without a Location header;
the helper now asserts that published contract. It still requires and verifies
Location for single-resource creates. Initial build analyzer suggestions about
collection membership were corrected to `Assert.Contains` before execution;
the executed rebuild reported no warnings. No assertions were disabled.

## Remaining execution record

| Required objectives | Status | Planned phase |
| --- | --- | --- |
| TC6-U01/U02/U12-U16 | Passed, seven identifiable enabled scenario tests | 2 complete |
| TC6-U03-U09 | Passed, seven identifiable enabled scenario tests | 3 complete |
| TC6-E01-E08 | Not Run | 4 |
| MA6-01/02 | Not Run | 5 |

Later phases must add the actual test methods, expected/observed results, defect
references, correction/retest and evidence links for every required scenario.
