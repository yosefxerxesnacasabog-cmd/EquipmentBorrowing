# Lab 6 requirements traceability (incremental)

The actual tests below live in
[CatalogManagementTests](../tests/EquipmentBorrowing.IntegrationTests/CatalogManagementTests.cs).
Borrowing scenarios live in
[BorrowingWorkflowTests](../tests/EquipmentBorrowing.IntegrationTests/BorrowingWorkflowTests.cs).
Each test has a `Scenario` trait matching the supplied TC6 ID. All requests pass
through the actual ASP.NET Core pipeline and each scenario uses its own migrated
PostgreSQL database. [ApiCheck](../tests/EquipmentBorrowing.IntegrationTests/Fixtures/ApiCheck.cs)
records request/status/body and independent before/after snapshots. GETs and
rejected mutations must not change rows. Assertions also verify expected saved
fields, defaults, identities and relationships, not just HTTP status.

## UC to automated scenario coverage

| UC | BR | API | Required TC6 | Actual implementation | Execution/evidence |
| --- | --- | --- | --- | --- | --- |
| UC-01 Catalog | BR-05-07,10,19 | 01 | U01,E07 | `U01_Catalog_matches_all_seeded_ids_names_and_availability_then_empty` | U01: see [Phase 2 execution](lab6-execution-record.md#phase-2---catalog-and-management); E07 pending |
| UC-02 Available | BR-10,19 | 01 | U02 | `U02_Available_filter_includes_only_E2_E3_E6_E7_then_none` | See Phase 2 execution |
| UC-03 Single issue | BR-08-11,14-16,19 | 10,13 | U03,E02,E03,E05,E07,E08 | `U03_Single_checkout_has_location_correct_dates_relationships_and_atomic_persisted_state` | U03: see Phase 3 execution below; E02/E03/E05/E07/E08 pending |
| UC-04 Active list | BR-14,19 | 14 | U04,U09 | `U04_Active_list_has_exact_seeded_loan_ids_students_and_equipment_without_returned_item`; U09 | See Phase 3 execution |
| UC-05 Return/history | BR-10,13-14,19 | 12,13 | U05,U14,E08 | `U05_Return_keeps_original_identity_dates_and_history_and_repeat_is_unchanged_conflict`; U14 | U05: Phase 3; U14: Phase 2; E08 pending |
| UC-06 Batch | BR-08-12,14-16,19 | 11 | U06,E02-E05,E07 | `U06_Batch_checkout_persists_both_distinct_loans_and_item_states_with_no_other_changes` | U06: Phase 3; E02-E05/E07 pending |
| UC-07 Student history | BR-14,19 | 03,15 | U07 | `U07_Student_history_preserves_active_returned_dates_and_distinguishes_empty_from_missing` | See Phase 3 execution |
| UC-08 Item history | BR-14,19 | 07,16 | U08,U16 | `U08_Equipment_histories_keep_exact_associations_and_empty_missing_semantics`; U16 | U08: Phase 3; U16: Phase 2 |
| UC-09 Search/order | BR-17,19 | 14 | U09,E03 | `U09_Search_filters_sorts_combination_reset_and_equal_date_ties_have_exact_membership_order` | U09: Phase 3; E03 pending |
| UC-12 Register student | BR-01-02,16,19 | 03,04 | U12,E01,E08 | `U12_Registration_returns_generated_identity_location_defaults_and_durable_student` | U12: Phase 2; E01/E08 pending |
| UC-13 Edit student | BR-01-03,14,16,19 | 02,03,05,15 | U13,E01,E06 | `U13_Search_and_edit_preserve_student_identity_and_active_returned_relationships` | U13: Phase 2; E01/E06 pending |
| UC-14 Eligibility | BR-04,08,13-14,19 | 06,10,12 | U14 | `U14_Restriction_blocks_issue_but_allows_return_and_permit_restores_issue` | See Phase 2 execution |
| UC-15 Register item | BR-05-06,10,16,19 | 07,08 | U15,E01,E08 | `U15_Equipment_registration_has_location_default_and_duplicate_rejection_without_writes` | U15: Phase 2; E01/E08 pending |
| UC-16 Edit item | BR-05-07,10,14,16,19 | 07,09,16 | U16,E01,E06 | `U16_Equipment_edit_keeps_unavailable_state_and_original_active_relationship` | U16: Phase 2; E01/E06 pending |

U/E abbreviate TC6-U/TC6-E. Shared route execution does not automatically complete
another scenario's additional objectives. Fixture checks from Phase 1 remain
infrastructure evidence and are not substituted for TC6 scenario completion.

## Actual HTTP operation coverage so far

| API | Actual Phase 2/3 HTTP scenario | Remaining work |
| --- | --- | --- |
| API-01 GET equipment | U01,U02; ID resolution U14/U16 | Full error/contract cases later |
| API-02 GET students | U13 matching and empty search; U14 ID resolution | Full edge cases later |
| API-03 GET student | U12 follows asserted Location; U13 before/after; U07 existing/missing | Other protocol edge cases later |
| API-04 POST student | U12 | E01 uniqueness/invalid tests later |
| API-05 PUT student | U13 | E01/E06 rejected edits later |
| API-06 PATCH eligibility | U14 restrict and permit | Other edge cases later |
| API-07 GET item | U15 follows asserted Location; U16 before/after; U08 existing/missing | Other protocol edge cases later |
| API-08 POST item | U15 success and normalized duplicate | Direct PostgreSQL uniqueness E01 later |
| API-09 PUT item | U16 | Protected fields E06 later |
| API-10 POST borrowing | U03 exact issue state; U14 restricted/re-enabled issue | Limits/invalid/stale/failure objectives later |
| API-11 POST checkout request | U06 two-item success and fresh all-or-none success state | Rejection and rollback E02-E05 later |
| API-12 POST return | U05 return/GET/repeat rejection; U14 while restricted | Recovery E08 later |
| API-13 GET borrowing | U03 follows asserted Location; U05 before/after; U06 both new loans | Protocol/missing edge cases later |
| API-14 GET borrowings | U04 active set; U09 search/status/ordering/ties/combined/reset/no-match | Invalid query E03 later |
| API-15 GET student history | U07 exact active/returned, empty and missing; U13/U14 | Other protocol edge cases later |
| API-16 GET item history | U08 active/returned/empty/missing; U16 relationship preservation | Other protocol edge cases later |

Machine-readable OpenAPI consistency, MA6-01/02 and TC6-E08 actual restart remain
pending. The [consolidated execution record](lab6-execution-record.md) records
the actual phase outcomes and sanitized captures. All 14 mapped use-case
scenarios passed in the Phase 3 run; see
[results and all-16-API operation coverage](evidence/lab6/phase3-results.json) and
[borrowing HTTP/database evidence](evidence/lab6/phase3-http-evidence.json).
This does not complete TC6-E01-E08, OpenAPI consistency or manual acceptance.
No `lab6-submitted` tag exists yet.
