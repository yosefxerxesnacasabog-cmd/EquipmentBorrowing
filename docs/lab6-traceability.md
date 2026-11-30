# Lab 6 requirements traceability

The actual tests below live in
[CatalogManagementTests](../tests/EquipmentBorrowing.IntegrationTests/CatalogManagementTests.cs).
Borrowing scenarios live in
[BorrowingWorkflowTests](../tests/EquipmentBorrowing.IntegrationTests/BorrowingWorkflowTests.cs).
Each test has a `Scenario` trait matching the supplied TC6 ID. Routing/status and
persistence claims use the actual ASP.NET Core pipeline and PostgreSQL. E07
explicitly identifies its controlled transport handlers and real persistence reads. [ApiCheck](../tests/EquipmentBorrowing.IntegrationTests/Fixtures/ApiCheck.cs)
records request/status/body and independent before/after snapshots. GETs and
rejected mutations must not change rows. Assertions also verify expected saved
fields, defaults, identities and relationships, not just HTTP status.

## UC to automated scenario coverage

| UC | BR | API | Required TC6 | Actual implementation | Execution/evidence |
| --- | --- | --- | --- | --- | --- |
| UC-01 Catalog | BR-05-07,10,19 | 01 | U01,E07 | `U01_Catalog_matches_all_seeded_ids_names_and_availability_then_empty` | U01: see [Phase 2 execution](lab6-execution-record.md#phase-2---catalog-and-management); E07 passed in Phase 4 |
| UC-02 Available | BR-10,19 | 01 | U02 | `U02_Available_filter_includes_only_E2_E3_E6_E7_then_none` | See Phase 2 execution |
| UC-03 Single issue | BR-08-11,14-16,19 | 10,13 | U03,E02,E03,E05,E07,E08 | `U03_Single_checkout_has_location_correct_dates_relationships_and_atomic_persisted_state` | U03 passed in Phase 3; E02/E03/E05/E07/E08 passed in Phase 4 |
| UC-04 Active list | BR-14,19 | 14 | U04,U09 | `U04_Active_list_has_exact_seeded_loan_ids_students_and_equipment_without_returned_item`; U09 | See Phase 3 execution |
| UC-05 Return/history | BR-10,13-14,19 | 12,13 | U05,U14,E08 | `U05_Return_keeps_original_identity_dates_and_history_and_repeat_is_unchanged_conflict`; U14 | U05: Phase 3; U14: Phase 2; E08 passed in Phase 4 |
| UC-06 Batch | BR-08-12,14-16,19 | 11 | U06,E02-E05,E07 | `U06_Batch_checkout_persists_both_distinct_loans_and_item_states_with_no_other_changes` | U06: Phase 3; E02-E05/E07 passed in Phase 4 |
| UC-07 Student history | BR-14,19 | 03,15 | U07 | `U07_Student_history_preserves_active_returned_dates_and_distinguishes_empty_from_missing` | See Phase 3 execution |
| UC-08 Item history | BR-14,19 | 07,16 | U08,U16 | `U08_Equipment_histories_keep_exact_associations_and_empty_missing_semantics`; U16 | U08: Phase 3; U16: Phase 2 |
| UC-09 Search/order | BR-17,19 | 14 | U09,E03 | `U09_Search_filters_sorts_combination_reset_and_equal_date_ties_have_exact_membership_order` | U09: Phase 3; E03 passed in Phase 4 |
| UC-12 Register student | BR-01-02,16,19 | 03,04 | U12,E01,E08 | `U12_Registration_returns_generated_identity_location_defaults_and_durable_student` | U12: Phase 2; E01/E08 passed in Phase 4 |
| UC-13 Edit student | BR-01-03,14,16,19 | 02,03,05,15 | U13,E01,E06 | `U13_Search_and_edit_preserve_student_identity_and_active_returned_relationships` | U13: Phase 2; E01/E06 passed in Phase 4 |
| UC-14 Eligibility | BR-04,08,13-14,19 | 06,10,12 | U14 | `U14_Restriction_blocks_issue_but_allows_return_and_permit_restores_issue` | See Phase 2 execution |
| UC-15 Register item | BR-05-06,10,16,19 | 07,08 | U15,E01,E08 | `U15_Equipment_registration_has_location_default_and_duplicate_rejection_without_writes` | U15: Phase 2; E01/E08 passed in Phase 4 |
| UC-16 Edit item | BR-05-07,10,14,16,19 | 07,09,16 | U16,E01,E06 | `U16_Equipment_edit_keeps_unavailable_state_and_original_active_relationship` | U16: Phase 2; E01/E06 passed in Phase 4 |

U/E abbreviate TC6-U/TC6-E. Shared route execution does not automatically complete
another scenario's additional objectives. Fixture checks from Phase 1 remain
infrastructure evidence and are not substituted for TC6 scenario completion.

## Actual HTTP operation coverage so far

| API | Actual Phase 2/3 HTTP scenario | Additional executed Phase 4 coverage |
| --- | --- | --- |
| API-01 GET equipment | U01,U02; ID resolution U14/U16 | E07 transport distinction; OpenAPI consistency and MA6-01/02 passed |
| API-02 GET students | U13 matching and empty search; U14 ID resolution | HTTP-only source review and MA6-02 independent API checks passed |
| API-03 GET student | U12 follows asserted Location; U13 before/after; U07 existing/missing | Required absent/empty semantics already verified; E08 persistence for created student/item |
| API-04 POST student | U12 | E01 normalized duplicates and direct unique constraints; E03 invalid create; E08 restart |
| API-05 PUT student | U13 | E01 normalized duplicate edit; E06 null/blank/duplicate update |
| API-06 PATCH eligibility | U14 restrict and permit | U14 transitions passed; HTTP-only source review and MA6 acceptance passed |
| API-07 GET item | U15 follows asserted Location; U16 before/after; U08 existing/missing | Required absent/empty semantics already verified; E08 persistence for created student/item |
| API-08 POST item | U15 success and normalized duplicate | E01 actual unique constraints; E03 invalid create; E08 restart |
| API-09 PUT item | U16 | E06 null/blank/duplicate/protected-field update |
| API-10 POST borrowing | U03 exact issue state; U14 restricted/re-enabled issue | E02 exact limits; E03 validation/FK/checks; E05 stale/unique active; E07 unknown outcome; E08 restart |
| API-11 POST checkout request | U06 two-item success and fresh all-or-none success state | E02 limits; E03 malformed/missing/conflict; E04 actual write rollback; E05 stale batch; E07 safe 500 |
| API-12 POST return | U05 return/GET/repeat rejection; U14 while restricted | E08 fresh context/connection and actual restart |
| API-13 GET borrowing | U03 follows asserted Location; U05 before/after; U06 both new loans | E03 missing loan 404; E08 restart |
| API-14 GET borrowings | U04 active set; U09 search/status/ordering/ties/combined/reset/no-match | E03 invalid status/sort/direction 400 |
| API-15 GET student history | U07 exact active/returned, empty and missing; U13/U14 | Required absent/empty semantics already verified; E08 persistence for created student/item |
| API-16 GET item history | U08 active/returned/empty/missing; U16 relationship preservation | Required absent/empty semantics already verified; E08 persistence for created student/item |

## Edge/failure implementation and evidence

All eight objectives below passed in the full Phase 4 run. Actual source:
[EdgeCaseTests](../tests/EquipmentBorrowing.IntegrationTests/EdgeCaseTests.cs),
[TransportFailureTests](../tests/EquipmentBorrowing.IntegrationTests/TransportFailureTests.cs),
[PersistenceRestartTests](../tests/EquipmentBorrowing.IntegrationTests/PersistenceRestartTests.cs).
Each named method's full parameterized execution and captured events are in
[Phase 4 evidence](evidence/lab6/phase4-evidence.json).

| TC6 | Actual implementation | Verified result / evidence |
| --- | --- | --- |
| E01 | `E01_Normalized_create_update_duplicates_are_rejected_by_API_and_actual_PostgreSQL` | 409 and actual unique-index rejection; fresh unchanged rows; passed |
| E02 | `E02_Exactly_three_succeeds_and_over_limit_rejects_without_partial_state` | Three independent limit subcases; exact active count/availability; passed |
| E03 | `E03_Protocol_rejections_have_safe_expected_status_and_unchanged_fresh_rows`, `E03_Business_and_reference_rejections_preserve_all_rows`, `E03_Direct_PostgreSQL_bypass_still_enforces_foreign_keys_and_date_status_checks` | 22 isolated protocol/business/direct-constraint cases; safe status/body, unchanged state; passed |
| E04 | `E04_Second_insert_fault_proves_first_write_was_visible_and_all_application_rows_rollback` | First write observed, probe 3, safe 500, independent full rollback; passed |
| E05 | `E05_Stale_checkout_conflicts_and_database_rejects_second_active_item_holder` | Independent client first issue; stale single/batch 409 and PostgreSQL filtered index rejection; passed |
| E06 | `E06_Clear_optional_fields_and_reject_blank_duplicate_or_protected_updates_without_history_changes` | Null clearing plus rejected edits, protected availability/history unchanged; passed |
| E07 | `E07a_Unreachable_transport_has_no_HTTP_response_and_is_distinct_from_server_status`, `E07b_Reachable_API_fault_returns_safe_500_and_client_reports_server_failure_without_partial_rows`, `E07c_Lost_ack_is_unknown_no_retry_until_readback_and_actual_PG_state_is_checked` | Four executions; no-response versus real 500, two actual persistence outcomes under simulated acknowledgement loss, fresh read before action, no blind retry; passed |
| E08 | `E08_Fresh_contexts_and_an_actual_API_process_restart_preserve_created_records_and_returned_history` | Automated fresh contexts/connection plus real production API process stop/new PID/start/readback; passed |

See [fault mechanisms, real-process harness and double limitations](lab6-fault-and-restart-methods.md).
E07 tests compile-link the actual desktop transport source. E07a proves only
client behavior. E07b/c separately execute actual API/PostgreSQL and verify fresh
state; simulated acknowledgement loss is not claimed as a physical commit break.

All 22 automated objectives and 16 API operations have executed evidence. The
[consolidated record](lab6-execution-record.md) contains expected/observed results,
compilation correction and full regression: 58 passed, zero failed/skipped.
[Phase 4 outcomes and actual process lifecycle](evidence/lab6/phase4-results.json)
supplement earlier [use-case operation coverage](evidence/lab6/phase3-results.json).
Phase 5 OpenAPI consistency passed: two dedicated methods in
[OpenApiConsistencyTests](../tests/EquipmentBorrowing.IntegrationTests/OpenApiConsistencyTests.cs)
and schema checks of actual exchanges in
[OpenApiContract](../tests/EquipmentBorrowing.IntegrationTests/Fixtures/OpenApiContract.cs).
The [60/60 regression results](evidence/lab6/phase5-results.json) include all
earlier TC6 checks. MA6-01/02 passed with student observations and final fresh
database comparison in [manual acceptance](lab6-manual-acceptance.md).
Supporting evidence: [student confirmations](evidence/lab6/phase5-observations.json),
[actual manual-environment API/desktop/DB captures](evidence/lab6/phase5-manual-api.json).
Final revision reference: `lab6-submitted`; resolve its SHA from Git. The
[submission checklist](lab6-submission-checklist.md) maps the cumulative
deliverables without replacing the original fourteen-case specifications.
