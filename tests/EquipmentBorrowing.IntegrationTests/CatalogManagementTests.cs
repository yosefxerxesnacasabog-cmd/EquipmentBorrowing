using System.Net;
using System.Text.Json;
using EquipmentBorrowing.IntegrationTests.Fixtures;
using Xunit.Abstractions;

namespace EquipmentBorrowing.IntegrationTests;

public sealed class CatalogManagementTests(ITestOutputHelper output)
{
    [Fact, Trait("Scenario", "TC6-U01")]
    public async Task U01_Catalog_matches_all_seeded_ids_names_and_availability_then_empty()
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var before = await scenario.SnapshotAsync();
        var items = await api.GetAsync("/api/v1/equipment");
        var expected = new Dictionary<string, (string Name, bool Available)>
        {
            ["EQ-001"] = ("Camera", false), ["EQ-002"] = ("Laptop", true),
            ["EQ-003"] = ("Projector", true), ["EQ-004"] = ("Tablet", false),
            ["EQ-005"] = ("Microphone", false), ["EQ-006"] = ("Tripod", true),
            ["EQ-007"] = ("Speaker", true)
        };
        Assert.Equal(expected.Keys.Order(), items.EnumerateArray().Select(x => x.GetProperty("equipmentCode").GetString()).Order());
        foreach (var item in items.EnumerateArray())
        {
            var code = item.GetProperty("equipmentCode").GetString()!;
            var row = Assert.Single(before.GetProperty("equipment").EnumerateArray(), x => x.GetProperty("Identifier").GetString() == code);
            Assert.Equal(row.GetProperty("Id").GetInt32(), item.GetProperty("id").GetInt32());
            Assert.Equal(expected[code].Name, item.GetProperty("name").GetString());
            Assert.Equal(expected[code].Available, item.GetProperty("isAvailable").GetBoolean());
            Assert.Equal(JsonValueKind.Null, item.GetProperty("description").ValueKind);
        }
        ApiCheck.Unchanged(before, await scenario.SnapshotAsync());
        await scenario.ResetAsync();
        await api.SetupSqlAsync("TRUNCATE TABLE \"Borrowings\", \"Equipment\", \"Students\" RESTART IDENTITY");
        Assert.Empty((await api.GetAsync("/api/v1/equipment")).EnumerateArray());
    }

    [Fact, Trait("Scenario", "TC6-U02")]
    public async Task U02_Available_filter_includes_only_E2_E3_E6_E7_then_none()
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var all = await api.GetAsync("/api/v1/equipment");
        var available = await api.GetAsync("/api/v1/equipment?available=true");
        Assert.Equal(new[] { "EQ-002", "EQ-003", "EQ-006", "EQ-007" },
            available.EnumerateArray().Select(x => x.GetProperty("equipmentCode").GetString()).Order().ToArray());
        Assert.All(available.EnumerateArray(), x => Assert.True(x.GetProperty("isAvailable").GetBoolean()));
        Assert.Equal(all.EnumerateArray().Where(x => x.GetProperty("isAvailable").GetBoolean()).Select(x => x.GetProperty("id").GetInt32()).Order(),
            available.EnumerateArray().Select(x => x.GetProperty("id").GetInt32()).Order());
        await scenario.ResetAsync();
        await api.SetupSqlAsync("UPDATE \"Equipment\" SET \"IsAvailable\"=false");
        Assert.Empty((await api.GetAsync("/api/v1/equipment?available=true")).EnumerateArray());
        Assert.Equal(7, (await api.GetAsync("/api/v1/equipment")).GetArrayLength());
    }

    [Fact, Trait("Scenario", "TC6-U12")]
    public async Task U12_Registration_returns_generated_identity_location_defaults_and_durable_student()
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var before = await scenario.SnapshotAsync();
        var student = await api.SendAsync(HttpMethod.Post, "/api/v1/students", HttpStatusCode.Created,
            new { studentNumber = "ST-500", fullName = "Eli Santos", contact = (string?)null });
        var id = student.GetProperty("id").GetInt32();
        Assert.True(id > 0);
        Assert.DoesNotContain(before.GetProperty("students").EnumerateArray(), x => x.GetProperty("Id").GetInt32() == id);
        Assert.Equal("ST-500", student.GetProperty("studentNumber").GetString());
        Assert.Equal("Eli Santos", student.GetProperty("fullName").GetString());
        Assert.True(student.GetProperty("isEligible").GetBoolean());
        Assert.Equal(JsonValueKind.Null, student.GetProperty("contact").ValueKind);
        ApiCheck.Unchanged(student, await api.GetAsync($"/api/v1/students/{id}"));
        var after = await scenario.SnapshotAsync();
        ApiCheck.OnlyRowAdded(before, after, "students", id);
        var row = ApiCheck.Row(after, "students", id);
        Assert.Equal("ST-500", row.GetProperty("StudentNumber").GetString());
        Assert.Equal("Eli Santos", row.GetProperty("Name").GetString());
        Assert.True(row.GetProperty("IsAllowedToBorrow").GetBoolean());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("Contact").ValueKind);
    }

    [Fact, Trait("Scenario", "TC6-U13")]
    public async Task U13_Search_and_edit_preserve_student_identity_and_active_returned_relationships()
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var found = await api.GetAsync("/api/v1/students?search=ST-100");
        var original = Assert.Single(found.EnumerateArray());
        Assert.Equal("ST-100", original.GetProperty("studentNumber").GetString());
        Assert.Empty((await api.GetAsync("/api/v1/students?search=NO-SUCH-STUDENT")).EnumerateArray());
        var id = original.GetProperty("id").GetInt32();
        ApiCheck.Unchanged(original, await api.GetAsync($"/api/v1/students/{id}"));
        var history = await api.GetAsync($"/api/v1/students/{id}/borrowings");
        Assert.Equal(new[] { "Active", "Returned" }, history.EnumerateArray().Select(x => x.GetProperty("status").GetString()).Order().ToArray());
        var before = await scenario.SnapshotAsync();
        var updated = await api.SendAsync(HttpMethod.Put, $"/api/v1/students/{id}", HttpStatusCode.OK,
            new { studentNumber = "ST-100", fullName = "Ada Updated", contact = "Local test contact" });
        Assert.Equal(id, updated.GetProperty("id").GetInt32());
        Assert.Equal("Ada Updated", updated.GetProperty("fullName").GetString());
        Assert.Equal("Local test contact", updated.GetProperty("contact").GetString());
        Assert.True(updated.GetProperty("isEligible").GetBoolean());
        ApiCheck.Unchanged(updated, await api.GetAsync($"/api/v1/students/{id}"));
        var freshHistory = await api.GetAsync($"/api/v1/students/{id}/borrowings");
        Assert.Equal(history.EnumerateArray().Select(x => x.GetProperty("id").GetInt32()), freshHistory.EnumerateArray().Select(x => x.GetProperty("id").GetInt32()));
        foreach (var loan in freshHistory.EnumerateArray())
        {
            Assert.Equal(id, loan.GetProperty("studentId").GetInt32());
            Assert.Equal("Ada Updated", loan.GetProperty("student").GetProperty("fullName").GetString());
        }
        var after = await scenario.SnapshotAsync();
        ApiCheck.OnlyRowChanged(before, after, "students", id);
        var row = ApiCheck.Row(after, "students", id);
        Assert.Equal("Ada Updated", row.GetProperty("Name").GetString());
        Assert.Equal("Local test contact", row.GetProperty("Contact").GetString());
        Assert.Equal("ST-100", row.GetProperty("StudentNumber").GetString());
    }

    [Fact, Trait("Scenario", "TC6-U14")]
    public async Task U14_Restriction_blocks_issue_but_allows_return_and_permit_restores_issue()
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var studentId = await api.StudentIdAsync("ST-100");
        var laptopId = await api.EquipmentIdAsync("EQ-002");
        var cameraId = await api.EquipmentIdAsync("EQ-001");
        var before = await scenario.SnapshotAsync();
        var cameraLoan = Assert.Single(before.GetProperty("borrowings").EnumerateArray(), x => x.GetProperty("EquipmentId").GetInt32() == cameraId);
        var loanId = cameraLoan.GetProperty("Id").GetInt32();
        var restricted = await api.SendAsync(HttpMethod.Patch, $"/api/v1/students/{studentId}/eligibility", HttpStatusCode.OK, new { isEligible = false });
        Assert.False(restricted.GetProperty("isEligible").GetBoolean());
        var restrictedState = await scenario.SnapshotAsync();
        ApiCheck.OnlyRowChanged(before, restrictedState, "students", studentId);
        Assert.False(ApiCheck.Row(restrictedState, "students", studentId).GetProperty("IsAllowedToBorrow").GetBoolean());
        await api.SendAsync(HttpMethod.Post, "/api/v1/borrowings", HttpStatusCode.Conflict,
            new { studentId, equipmentId = laptopId, expectedReturnDate = FixedClock.D.AddDays(2) });
        var returned = await api.SendAsync(HttpMethod.Post, $"/api/v1/borrowings/{loanId}/return", HttpStatusCode.OK, new { });
        Assert.Equal(loanId, returned.GetProperty("id").GetInt32());
        Assert.Equal("Returned", returned.GetProperty("status").GetString());
        Assert.Equal(FixedClock.D.ToString("yyyy-MM-dd"), returned.GetProperty("returnedDate").GetString());
        var afterReturn = await scenario.SnapshotAsync();
        Assert.Equal(before.GetProperty("borrowings").GetArrayLength(), afterReturn.GetProperty("borrowings").GetArrayLength());
        Assert.Equal(studentId, ApiCheck.Row(afterReturn, "borrowings", loanId).GetProperty("StudentId").GetInt32());
        Assert.Equal("Returned", ApiCheck.Row(afterReturn, "borrowings", loanId).GetProperty("Status").GetString());
        Assert.Equal(FixedClock.D.ToString("yyyy-MM-dd"), ApiCheck.Row(afterReturn, "borrowings", loanId).GetProperty("ActualReturnDate").GetString());
        Assert.True(ApiCheck.Row(afterReturn, "equipment", cameraId).GetProperty("IsAvailable").GetBoolean());
        var permitted = await api.SendAsync(HttpMethod.Patch, $"/api/v1/students/{studentId}/eligibility", HttpStatusCode.OK, new { isEligible = true });
        Assert.True(permitted.GetProperty("isEligible").GetBoolean());
        ApiCheck.OnlyRowChanged(afterReturn, await scenario.SnapshotAsync(), "students", studentId);
        var issued = await api.SendAsync(HttpMethod.Post, "/api/v1/borrowings", HttpStatusCode.Created,
            new { studentId, equipmentId = laptopId, expectedReturnDate = FixedClock.D.AddDays(2) });
        var afterIssue = await scenario.SnapshotAsync();
        var newId = issued.GetProperty("id").GetInt32();
        Assert.Equal("Active", issued.GetProperty("status").GetString());
        Assert.Equal(studentId, issued.GetProperty("studentId").GetInt32());
        Assert.Equal(laptopId, issued.GetProperty("equipmentId").GetInt32());
        Assert.Equal(before.GetProperty("borrowings").GetArrayLength() + 1, afterIssue.GetProperty("borrowings").GetArrayLength());
        Assert.Equal(studentId, ApiCheck.Row(afterIssue, "borrowings", newId).GetProperty("StudentId").GetInt32());
        Assert.Equal(laptopId, ApiCheck.Row(afterIssue, "borrowings", newId).GetProperty("EquipmentId").GetInt32());
        Assert.False(ApiCheck.Row(afterIssue, "equipment", laptopId).GetProperty("IsAvailable").GetBoolean());
        Assert.Equal("Returned", ApiCheck.Row(afterIssue, "borrowings", loanId).GetProperty("Status").GetString());
        Assert.Equal(3, (await api.GetAsync($"/api/v1/students/{studentId}/borrowings")).GetArrayLength());
    }

    [Fact, Trait("Scenario", "TC6-U15")]
    public async Task U15_Equipment_registration_has_location_default_and_duplicate_rejection_without_writes()
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var before = await scenario.SnapshotAsync();
        var item = await api.SendAsync(HttpMethod.Post, "/api/v1/equipment", HttpStatusCode.Created,
            new { equipmentCode = "EQ-008", name = "Scanner", description = (string?)null });
        var id = item.GetProperty("id").GetInt32();
        Assert.True(id > 0);
        Assert.DoesNotContain(before.GetProperty("equipment").EnumerateArray(), x => x.GetProperty("Id").GetInt32() == id);
        Assert.Equal("EQ-008", item.GetProperty("equipmentCode").GetString());
        Assert.Equal("Scanner", item.GetProperty("name").GetString());
        Assert.True(item.GetProperty("isAvailable").GetBoolean());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("description").ValueKind);
        ApiCheck.Unchanged(item, await api.GetAsync($"/api/v1/equipment/{id}"));
        var after = await scenario.SnapshotAsync();
        ApiCheck.OnlyRowAdded(before, after, "equipment", id);
        var row = ApiCheck.Row(after, "equipment", id);
        Assert.Equal("EQ-008", row.GetProperty("Identifier").GetString());
        Assert.Equal("Scanner", row.GetProperty("Name").GetString());
        Assert.True(row.GetProperty("IsAvailable").GetBoolean());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("Description").ValueKind);
        await api.SendAsync(HttpMethod.Post, "/api/v1/equipment", HttpStatusCode.Conflict,
            new { equipmentCode = " eq-001 ", name = "Duplicate" });
        ApiCheck.Unchanged(after, await scenario.SnapshotAsync());
    }

    [Fact, Trait("Scenario", "TC6-U16")]
    public async Task U16_Equipment_edit_keeps_unavailable_state_and_original_active_relationship()
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var id = await api.EquipmentIdAsync("EQ-001");
        var original = await api.GetAsync($"/api/v1/equipment/{id}");
        Assert.False(original.GetProperty("isAvailable").GetBoolean());
        var history = await api.GetAsync($"/api/v1/equipment/{id}/borrowings");
        var before = await scenario.SnapshotAsync();
        var item = await api.SendAsync(HttpMethod.Put, $"/api/v1/equipment/{id}", HttpStatusCode.OK,
            new { equipmentCode = "EQ-001", name = "Camera Updated", description = "Updated test description" });
        Assert.Equal(id, item.GetProperty("id").GetInt32());
        Assert.Equal("EQ-001", item.GetProperty("equipmentCode").GetString());
        Assert.Equal("Camera Updated", item.GetProperty("name").GetString());
        Assert.Equal("Updated test description", item.GetProperty("description").GetString());
        Assert.False(item.GetProperty("isAvailable").GetBoolean());
        ApiCheck.Unchanged(item, await api.GetAsync($"/api/v1/equipment/{id}"));
        var freshHistory = await api.GetAsync($"/api/v1/equipment/{id}/borrowings");
        var originalLoan = Assert.Single(history.EnumerateArray());
        var loan = Assert.Single(freshHistory.EnumerateArray());
        Assert.Equal(originalLoan.GetProperty("id").GetInt32(), loan.GetProperty("id").GetInt32());
        Assert.Equal(id, loan.GetProperty("equipmentId").GetInt32());
        Assert.Equal(originalLoan.GetProperty("studentId").GetInt32(), loan.GetProperty("studentId").GetInt32());
        Assert.Equal("Active", loan.GetProperty("status").GetString());
        Assert.Equal("Camera Updated", loan.GetProperty("equipment").GetProperty("name").GetString());
        var after = await scenario.SnapshotAsync();
        ApiCheck.OnlyRowChanged(before, after, "equipment", id);
        var row = ApiCheck.Row(after, "equipment", id);
        Assert.Equal("Camera Updated", row.GetProperty("Name").GetString());
        Assert.Equal("Updated test description", row.GetProperty("Description").GetString());
        Assert.False(row.GetProperty("IsAvailable").GetBoolean());
    }
}
