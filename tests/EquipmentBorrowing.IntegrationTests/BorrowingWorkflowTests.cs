using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using EquipmentBorrowing.IntegrationTests.Fixtures;
using Xunit.Abstractions;

namespace EquipmentBorrowing.IntegrationTests;

public sealed class BorrowingWorkflowTests(ITestOutputHelper output)
{
    [Fact, Trait("Scenario", "TC6-U03")]
    public async Task U03_Single_checkout_has_location_correct_dates_relationships_and_atomic_persisted_state()
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var studentId = await api.StudentIdAsync("ST-400");
        var itemId = await api.EquipmentIdAsync("EQ-002");
        var before = await scenario.SnapshotAsync();
        var loan = await api.SendAsync(HttpMethod.Post, "/api/v1/borrowings", HttpStatusCode.Created,
            new { studentId, equipmentId = itemId, expectedReturnDate = FixedClock.D.AddDays(2) });
        var id = loan.GetProperty("id").GetInt32();
        Assert.True(id > 0);
        ApiCheck.Unchanged(loan, await api.GetAsync($"/api/v1/borrowings/{id}"));
        var after = await scenario.SnapshotAsync();
        AssertNewCheckout(before, after, studentId, new[] { itemId }, new[] { id });
        AssertLoanMatchesRows(loan, after);
    }

    [Fact, Trait("Scenario", "TC6-U04")]
    public async Task U04_Active_list_has_exact_seeded_loan_ids_students_and_equipment_without_returned_item()
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var before = await scenario.SnapshotAsync();
        var loans = await api.GetAsync("/api/v1/borrowings?status=Active");
        Assert.Equal(new[] { "EQ-001", "EQ-004", "EQ-005" },
            loans.EnumerateArray().Select(x => x.GetProperty("equipment").GetProperty("equipmentCode").GetString()).Order().ToArray());
        Assert.Equal(before.GetProperty("borrowings").EnumerateArray().Where(x => x.GetProperty("Status").GetString() == "Active").Select(x => x.GetProperty("Id").GetInt32()).Order(),
            loans.EnumerateArray().Select(x => x.GetProperty("id").GetInt32()).Order());
        foreach (var loan in loans.EnumerateArray())
        {
            Assert.Equal("Active", loan.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Null, loan.GetProperty("returnedDate").ValueKind);
            AssertLoanMatchesRows(loan, before);
            var camera = loan.GetProperty("equipment").GetProperty("equipmentCode").GetString() == "EQ-001";
            Assert.Equal(camera ? "ST-100" : "ST-300", loan.GetProperty("student").GetProperty("studentNumber").GetString());
        }
        ApiCheck.Unchanged(before, await scenario.SnapshotAsync());
    }

    [Fact, Trait("Scenario", "TC6-U05")]
    public async Task U05_Return_keeps_original_identity_dates_and_history_and_repeat_is_unchanged_conflict()
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var itemId = await api.EquipmentIdAsync("EQ-001");
        var before = await scenario.SnapshotAsync();
        var oldRow = Assert.Single(before.GetProperty("borrowings").EnumerateArray(), x => x.GetProperty("EquipmentId").GetInt32() == itemId);
        var id = oldRow.GetProperty("Id").GetInt32();
        AssertLoanMatchesRows(await api.GetAsync($"/api/v1/borrowings/{id}"), before);
        var returned = await api.SendAsync(HttpMethod.Post, $"/api/v1/borrowings/{id}/return", HttpStatusCode.OK, new { });
        Assert.Equal(id, returned.GetProperty("id").GetInt32());
        Assert.Equal("Returned", returned.GetProperty("status").GetString());
        Assert.Equal(FixedClock.D.ToString("yyyy-MM-dd"), returned.GetProperty("returnedDate").GetString());
        Assert.Equal(FixedClock.D.AddDays(-9).ToString("yyyy-MM-dd"), returned.GetProperty("borrowedDate").GetString());
        Assert.Equal(FixedClock.D.AddDays(-1).ToString("yyyy-MM-dd"), returned.GetProperty("expectedReturnDate").GetString());
        ApiCheck.Unchanged(returned, await api.GetAsync($"/api/v1/borrowings/{id}"));
        var after = await scenario.SnapshotAsync();
        var expected = JsonNode.Parse(before.GetRawText())!;
        var row = expected["borrowings"]!.AsArray().Single(x => x!["Id"]!.GetValue<int>() == id)!;
        row["Status"] = "Returned";
        row["ActualReturnDate"] = FixedClock.D.ToString("yyyy-MM-dd");
        expected["equipment"]!.AsArray().Single(x => x!["Id"]!.GetValue<int>() == itemId)!["IsAvailable"] = true;
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(after.GetRawText())), "Only the original loan's return fields and its item availability may change.");
        AssertLoanMatchesRows(returned, after);
        await api.SendAsync(HttpMethod.Post, $"/api/v1/borrowings/{id}/return", HttpStatusCode.Conflict, new { });
        ApiCheck.Unchanged(after, await scenario.SnapshotAsync());
    }

    [Fact, Trait("Scenario", "TC6-U06")]
    public async Task U06_Batch_checkout_persists_both_distinct_loans_and_item_states_with_no_other_changes()
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var studentId = await api.StudentIdAsync("ST-400");
        var itemIds = new[] { await api.EquipmentIdAsync("EQ-002"), await api.EquipmentIdAsync("EQ-006") };
        var before = await scenario.SnapshotAsync();
        var response = await api.SendAsync(HttpMethod.Post, "/api/v1/checkout-requests", HttpStatusCode.Created,
            new { studentId, equipmentIds = itemIds, expectedReturnDate = FixedClock.D.AddDays(2) });
        Assert.Equal(new[] { "borrowings" }, response.EnumerateObject().Select(x => x.Name).ToArray());
        var loans = response.GetProperty("borrowings");
        Assert.Equal(2, loans.GetArrayLength());
        var loanIds = loans.EnumerateArray().Select(x => x.GetProperty("id").GetInt32()).ToArray();
        Assert.Equal(2, loanIds.Distinct().Count());
        Assert.All(loanIds, id => Assert.True(id > 0));
        Assert.Equal(itemIds.Order(), loans.EnumerateArray().Select(x => x.GetProperty("equipmentId").GetInt32()).Order());
        var after = await scenario.SnapshotAsync();
        AssertNewCheckout(before, after, studentId, itemIds, loanIds);
        foreach (var loan in loans.EnumerateArray())
        {
            AssertLoanMatchesRows(loan, after);
            ApiCheck.Unchanged(loan, await api.GetAsync($"/api/v1/borrowings/{loan.GetProperty("id").GetInt32()}"));
        }
    }

    [Fact, Trait("Scenario", "TC6-U07")]
    public async Task U07_Student_history_preserves_active_returned_dates_and_distinguishes_empty_from_missing()
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var studentId = await api.StudentIdAsync("ST-100");
        var emptyId = await api.StudentIdAsync("ST-400");
        var before = await scenario.SnapshotAsync();
        var student = await api.GetAsync($"/api/v1/students/{studentId}");
        Assert.Equal("ST-100", student.GetProperty("studentNumber").GetString());
        var history = await api.GetAsync($"/api/v1/students/{studentId}/borrowings");
        Assert.Equal(2, history.GetArrayLength());
        Assert.Equal(new[] { "EQ-001", "EQ-003" }, history.EnumerateArray().Select(x => x.GetProperty("equipment").GetProperty("equipmentCode").GetString()).Order().ToArray());
        Assert.Equal(before.GetProperty("borrowings").EnumerateArray().Where(x => x.GetProperty("StudentId").GetInt32() == studentId).Select(x => x.GetProperty("Id").GetInt32()).Order(),
            history.EnumerateArray().Select(x => x.GetProperty("id").GetInt32()).Order());
        foreach (var loan in history.EnumerateArray())
        {
            Assert.Equal(studentId, loan.GetProperty("studentId").GetInt32());
            AssertLoanMatchesRows(loan, before);
            var camera = loan.GetProperty("equipment").GetProperty("equipmentCode").GetString() == "EQ-001";
            Assert.Equal(camera ? "Active" : "Returned", loan.GetProperty("status").GetString());
            Assert.Equal(FixedClock.D.AddDays(camera ? -9 : -8).ToString("yyyy-MM-dd"), loan.GetProperty("borrowedDate").GetString());
            Assert.Equal(FixedClock.D.AddDays(camera ? -1 : 2).ToString("yyyy-MM-dd"), loan.GetProperty("expectedReturnDate").GetString());
            if (camera) Assert.Equal(JsonValueKind.Null, loan.GetProperty("returnedDate").ValueKind);
            else Assert.Equal(FixedClock.D.AddDays(-2).ToString("yyyy-MM-dd"), loan.GetProperty("returnedDate").GetString());
        }
        Assert.Empty((await api.GetAsync($"/api/v1/students/{emptyId}/borrowings")).EnumerateArray());
        var missingId = before.GetProperty("students").EnumerateArray().Max(x => x.GetProperty("Id").GetInt32()) + 1000;
        await api.SendAsync(HttpMethod.Get, $"/api/v1/students/{missingId}", HttpStatusCode.NotFound);
        await api.SendAsync(HttpMethod.Get, $"/api/v1/students/{missingId}/borrowings", HttpStatusCode.NotFound);
        ApiCheck.Unchanged(before, await scenario.SnapshotAsync());
    }

    [Fact, Trait("Scenario", "TC6-U08")]
    public async Task U08_Equipment_histories_keep_exact_associations_and_empty_missing_semantics()
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var before = await scenario.SnapshotAsync();
        foreach (var code in new[] { "EQ-001", "EQ-003", "EQ-002" })
        {
            var itemId = await api.EquipmentIdAsync(code);
            var item = await api.GetAsync($"/api/v1/equipment/{itemId}");
            Assert.Equal(code, item.GetProperty("equipmentCode").GetString());
            var history = await api.GetAsync($"/api/v1/equipment/{itemId}/borrowings");
            if (code == "EQ-002") { Assert.Empty(history.EnumerateArray()); continue; }
            var loan = Assert.Single(history.EnumerateArray());
            Assert.Equal(itemId, loan.GetProperty("equipmentId").GetInt32());
            Assert.Equal("ST-100", loan.GetProperty("student").GetProperty("studentNumber").GetString());
            Assert.Equal(code == "EQ-001" ? "Active" : "Returned", loan.GetProperty("status").GetString());
            AssertLoanMatchesRows(loan, before);
        }
        var missingId = before.GetProperty("equipment").EnumerateArray().Max(x => x.GetProperty("Id").GetInt32()) + 1000;
        await api.SendAsync(HttpMethod.Get, $"/api/v1/equipment/{missingId}", HttpStatusCode.NotFound);
        await api.SendAsync(HttpMethod.Get, $"/api/v1/equipment/{missingId}/borrowings", HttpStatusCode.NotFound);
        ApiCheck.Unchanged(before, await scenario.SnapshotAsync());
    }

    [Fact, Trait("Scenario", "TC6-U09")]
    public async Task U09_Search_filters_sorts_combination_reset_and_equal_date_ties_have_exact_membership_order()
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var before = await scenario.SnapshotAsync();
        var rows = before.GetProperty("borrowings").EnumerateArray().ToArray();
        var allIds = rows.Select(x => x.GetProperty("Id").GetInt32()).ToArray();
        var adaId = await api.StudentIdAsync("ST-100");
        var adaIds = rows.Where(x => x.GetProperty("StudentId").GetInt32() == adaId).Select(x => x.GetProperty("Id").GetInt32()).ToArray();
        var cameraId = await api.EquipmentIdAsync("EQ-001");
        var cameraLoanId = Assert.Single(rows, x => x.GetProperty("EquipmentId").GetInt32() == cameraId).GetProperty("Id").GetInt32();
        foreach (var search in new[] { "aD", "sT-1" })
            AssertMembership(await api.GetAsync($"/api/v1/borrowings?search={search}"), adaIds, before);
        AssertMembership(await api.GetAsync("/api/v1/borrowings?search=aMeR"), new[] { cameraLoanId }, before);
        foreach (var status in new[] { "All", "Active", "Returned" })
        {
            var ids = rows.Where(x => status == "All" || x.GetProperty("Status").GetString() == status).Select(x => x.GetProperty("Id").GetInt32()).ToArray();
            AssertMembership(await api.GetAsync($"/api/v1/borrowings?status={status}"), ids, before);
        }
        // Seed E4/E5 have equal checkout dates, and E3/E4/E5 equal due dates:
        // independent persisted values define both membership and stable ID ties.
        Assert.Contains(rows.GroupBy(x => x.GetProperty("DateBorrowed").GetString()), x => x.Count() > 1);
        Assert.Contains(rows.GroupBy(x => x.GetProperty("ExpectedReturnDate").GetString()), x => x.Count() > 1);
        foreach (var (sort, column) in new[] { ("borrowedDate", "DateBorrowed"), ("expectedReturnDate", "ExpectedReturnDate") })
        foreach (var direction in new[] { "asc", "desc" })
        {
            var result = await api.GetAsync($"/api/v1/borrowings?sort={sort}&direction={direction}");
            var expected = direction == "asc"
                ? rows.OrderBy(x => x.GetProperty(column).GetString()).ThenBy(x => x.GetProperty("Id").GetInt32())
                : rows.OrderByDescending(x => x.GetProperty(column).GetString()).ThenBy(x => x.GetProperty("Id").GetInt32());
            Assert.Equal(expected.Select(x => x.GetProperty("Id").GetInt32()), result.EnumerateArray().Select(x => x.GetProperty("id").GetInt32()));
            AssertMembership(result, allIds, before);
        }
        var returnedAdaId = Assert.Single(rows, x => x.GetProperty("StudentId").GetInt32() == adaId && x.GetProperty("Status").GetString() == "Returned").GetProperty("Id").GetInt32();
        AssertMembership(await api.GetAsync("/api/v1/borrowings?search=aD&status=Returned&sort=expectedReturnDate&direction=desc"), new[] { returnedAdaId }, before);
        var reset = await api.GetAsync("/api/v1/borrowings");
        AssertMembership(reset, allIds, before);
        Assert.Equal(rows.OrderBy(x => x.GetProperty("DateBorrowed").GetString()).ThenBy(x => x.GetProperty("Id").GetInt32()).Select(x => x.GetProperty("Id").GetInt32()),
            reset.EnumerateArray().Select(x => x.GetProperty("id").GetInt32()));
        AssertMembership(await api.GetAsync("/api/v1/borrowings?search=DOES-NOT-MATCH"), Array.Empty<int>(), before);
        ApiCheck.Unchanged(before, await scenario.SnapshotAsync());
    }

    internal static void AssertNewCheckout(JsonElement before, JsonElement after, int studentId, int[] itemIds, int[] loanIds)
    {
        Assert.Equal(itemIds.Length, loanIds.Length);
        Assert.Equal(before.GetProperty("borrowings").GetArrayLength() + loanIds.Length, after.GetProperty("borrowings").GetArrayLength());
        var expected = JsonNode.Parse(before.GetRawText())!;
        foreach (var id in loanIds)
        {
            Assert.DoesNotContain(before.GetProperty("borrowings").EnumerateArray(), x => x.GetProperty("Id").GetInt32() == id);
            var row = ApiCheck.Row(after, "borrowings", id);
            Assert.Equal(studentId, row.GetProperty("StudentId").GetInt32());
            Assert.Contains(row.GetProperty("EquipmentId").GetInt32(), itemIds);
            Assert.Equal("Active", row.GetProperty("Status").GetString());
            Assert.Equal(FixedClock.D.ToString("yyyy-MM-dd"), row.GetProperty("DateBorrowed").GetString());
            Assert.Equal(FixedClock.D.AddDays(2).ToString("yyyy-MM-dd"), row.GetProperty("ExpectedReturnDate").GetString());
            Assert.Equal(JsonValueKind.Null, row.GetProperty("ActualReturnDate").ValueKind);
            expected["borrowings"]!.AsArray().Add(JsonNode.Parse(row.GetRawText()));
        }
        Assert.Equal(itemIds.Order(), loanIds.Select(id => ApiCheck.Row(after, "borrowings", id).GetProperty("EquipmentId").GetInt32()).Order());
        // Snapshots are ordered by ID, while batch response order is not assumed.
        var sorted = expected["borrowings"]!.AsArray().Select(x => x!.DeepClone()).OrderBy(x => x["Id"]!.GetValue<int>()).ToArray();
        expected["borrowings"] = new JsonArray(sorted);
        foreach (var id in itemIds)
        {
            Assert.True(ApiCheck.Row(before, "equipment", id).GetProperty("IsAvailable").GetBoolean());
            expected["equipment"]!.AsArray().Single(x => x!["Id"]!.GetValue<int>() == id)!["IsAvailable"] = false;
        }
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(after.GetRawText())), "Checkout may add only requested loans and update their items' availability.");
    }

    private static void AssertMembership(JsonElement loans, int[] expectedIds, JsonElement state)
    {
        Assert.Equal(expectedIds.Order(), loans.EnumerateArray().Select(x => x.GetProperty("id").GetInt32()).Order());
        foreach (var loan in loans.EnumerateArray()) AssertLoanMatchesRows(loan, state);
    }

    internal static void AssertLoanMatchesRows(JsonElement loan, JsonElement state)
    {
        var row = ApiCheck.Row(state, "borrowings", loan.GetProperty("id").GetInt32());
        var studentId = row.GetProperty("StudentId").GetInt32();
        var itemId = row.GetProperty("EquipmentId").GetInt32();
        Assert.Equal(studentId, loan.GetProperty("studentId").GetInt32());
        Assert.Equal(itemId, loan.GetProperty("equipmentId").GetInt32());
        Assert.Equal(row.GetProperty("DateBorrowed").GetString(), loan.GetProperty("borrowedDate").GetString());
        Assert.Equal(row.GetProperty("ExpectedReturnDate").GetString(), loan.GetProperty("expectedReturnDate").GetString());
        Assert.Equal(row.GetProperty("ActualReturnDate").GetString(), loan.GetProperty("returnedDate").GetString());
        Assert.Equal(row.GetProperty("Status").GetString(), loan.GetProperty("status").GetString());
        var student = ApiCheck.Row(state, "students", studentId);
        var nestedStudent = loan.GetProperty("student");
        Assert.Equal(studentId, nestedStudent.GetProperty("id").GetInt32());
        Assert.Equal(student.GetProperty("StudentNumber").GetString(), nestedStudent.GetProperty("studentNumber").GetString());
        Assert.Equal(student.GetProperty("Name").GetString(), nestedStudent.GetProperty("fullName").GetString());
        Assert.Equal(student.GetProperty("Contact").GetString(), nestedStudent.GetProperty("contact").GetString());
        Assert.Equal(student.GetProperty("IsAllowedToBorrow").GetBoolean(), nestedStudent.GetProperty("isEligible").GetBoolean());
        var item = ApiCheck.Row(state, "equipment", itemId);
        var nestedItem = loan.GetProperty("equipment");
        Assert.Equal(itemId, nestedItem.GetProperty("id").GetInt32());
        Assert.Equal(item.GetProperty("Identifier").GetString(), nestedItem.GetProperty("equipmentCode").GetString());
        Assert.Equal(item.GetProperty("Name").GetString(), nestedItem.GetProperty("name").GetString());
        Assert.Equal(item.GetProperty("Description").GetString(), nestedItem.GetProperty("description").GetString());
        Assert.Equal(item.GetProperty("IsAvailable").GetBoolean(), nestedItem.GetProperty("isAvailable").GetBoolean());
    }
}
