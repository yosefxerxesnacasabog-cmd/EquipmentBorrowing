using System.Net;
using System.Text.Json;
using EquipmentBorrowing.IntegrationTests.Fixtures;
using Npgsql;
using Xunit.Abstractions;

namespace EquipmentBorrowing.IntegrationTests;

public sealed class EdgeCaseTests(ITestOutputHelper output)
{
    [Fact, Trait("Scenario", "TC6-E01")]
    public async Task E01_Normalized_create_update_duplicates_are_rejected_by_API_and_actual_PostgreSQL()
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var studentId = await api.StudentIdAsync("ST-400");
        var itemId = await api.EquipmentIdAsync("EQ-002");
        await api.SendAsync(HttpMethod.Post, "/api/v1/students", HttpStatusCode.Conflict, new { studentNumber = " st-100 ", fullName = "Duplicate" });
        await api.SendAsync(HttpMethod.Put, $"/api/v1/students/{studentId}", HttpStatusCode.Conflict, new { studentNumber = " St-100 ", fullName = "Duplicate", contact = (string?)null });
        await api.SendAsync(HttpMethod.Post, "/api/v1/equipment", HttpStatusCode.Conflict, new { equipmentCode = " eq-001 ", name = "Duplicate" });
        await api.SendAsync(HttpMethod.Put, $"/api/v1/equipment/{itemId}", HttpStatusCode.Conflict, new { equipmentCode = " Eq-001 ", name = "Duplicate", description = (string?)null });
        await DatabaseProbe.RejectedAsync(scenario, output,
            """INSERT INTO "Students" ("StudentNumber","Name","IsAllowedToBorrow") VALUES (' st-100 ','Direct duplicate',true)""",
            PostgresErrorCodes.UniqueViolation, "IX_Students_NormalizedStudentNumber");
        await DatabaseProbe.RejectedAsync(scenario, output,
            """UPDATE "Students" SET "StudentNumber"=' St-100 ' WHERE "Id"=@id""",
            PostgresErrorCodes.UniqueViolation, "IX_Students_NormalizedStudentNumber", new NpgsqlParameter("id", studentId));
        await DatabaseProbe.RejectedAsync(scenario, output,
            """INSERT INTO "Equipment" ("Identifier","Name","IsAvailable") VALUES (' eq-001 ','Direct duplicate',true)""",
            PostgresErrorCodes.UniqueViolation, "IX_Equipment_NormalizedIdentifier");
        await DatabaseProbe.RejectedAsync(scenario, output,
            """UPDATE "Equipment" SET "Identifier"=' Eq-001 ' WHERE "Id"=@id""",
            PostgresErrorCodes.UniqueViolation, "IX_Equipment_NormalizedIdentifier", new NpgsqlParameter("id", itemId));
    }

    [Theory, Trait("Scenario", "TC6-E02")]
    [InlineData("ST-300", false, 201)]
    [InlineData("ST-100", true, 201)]
    [InlineData("ST-300", true, 409)]
    public async Task E02_Exactly_three_succeeds_and_over_limit_rejects_without_partial_state(string studentNumber, bool batch, int expectedStatus)
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var studentId = await api.StudentIdAsync(studentNumber);
        var e2 = await api.EquipmentIdAsync("EQ-002");
        var e6 = await api.EquipmentIdAsync("EQ-006");
        var before = await scenario.SnapshotAsync();
        var result = batch
            ? await api.SendAsync(HttpMethod.Post, "/api/v1/checkout-requests", (HttpStatusCode)expectedStatus, new { studentId, equipmentIds = new[] { e2, e6 }, expectedReturnDate = FixedClock.D.AddDays(2) })
            : await api.SendAsync(HttpMethod.Post, "/api/v1/borrowings", (HttpStatusCode)expectedStatus, new { studentId, equipmentId = e2, expectedReturnDate = FixedClock.D.AddDays(2) });
        var after = await scenario.SnapshotAsync();
        var active = after.GetProperty("borrowings").EnumerateArray().Count(x => x.GetProperty("StudentId").GetInt32() == studentId && x.GetProperty("Status").GetString() == "Active");
        if (expectedStatus == 409)
        {
            Assert.Equal(2, active);
            ApiCheck.Unchanged(before, after);
            Assert.True(ApiCheck.Row(after, "equipment", e2).GetProperty("IsAvailable").GetBoolean());
            Assert.True(ApiCheck.Row(after, "equipment", e6).GetProperty("IsAvailable").GetBoolean());
        }
        else
        {
            Assert.Equal(3, active);
            var ids = batch ? result.GetProperty("borrowings").EnumerateArray().Select(x => x.GetProperty("id").GetInt32()).ToArray() : new[] { result.GetProperty("id").GetInt32() };
            BorrowingWorkflowTests.AssertNewCheckout(before, after, studentId, batch ? new[] { e2, e6 } : new[] { e2 }, ids);
        }
    }

    [Theory, Trait("Scenario", "TC6-E03")]
    [InlineData("POST", "/api/v1/students", "{", 400)]
    [InlineData("POST", "/api/v1/students", "{\"studentNumber\":\"ST-500\",\"fullName\":\" \"}", 400)]
    [InlineData("POST", "/api/v1/equipment", "{\"equipmentCode\":\"EQ-008\",\"name\":\" \"}", 400)]
    [InlineData("POST", "/api/v1/borrowings", "{\"studentId\":\"wrong\"}", 400)]
    [InlineData("POST", "/api/v1/borrowings", "{\"studentId\":\"@S4\",\"equipmentId\":\"@E2\",\"expectedReturnDate\":\"invalid\"}", 400)]
    [InlineData("POST", "/api/v1/checkout-requests", "{\"studentId\":\"@S4\",\"equipmentIds\":[\"@E2\",\"@E2\"],\"expectedReturnDate\":\"@DUE\"}", 400)]
    [InlineData("POST", "/api/v1/checkout-requests", "{\"studentId\":\"@S4\",\"equipmentIds\":[\"@E2\"],\"expectedReturnDate\":\"@DUE\"}", 400)]
    [InlineData("GET", "/api/v1/borrowings?status=Invalid", null, 400)]
    [InlineData("GET", "/api/v1/borrowings?sort=Invalid", null, 400)]
    [InlineData("GET", "/api/v1/borrowings?direction=Invalid", null, 400)]
    [InlineData("GET", "/api/v1/borrowings/999999", null, 404)]
    [InlineData("GET", "/api/v1/missing-route", null, 404)]
    [InlineData("DELETE", "/api/v1/equipment", null, 405)]
    public async Task E03_Protocol_rejections_have_safe_expected_status_and_unchanged_fresh_rows(string method, string route, string? rawBody, int status)
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        if (rawBody?.Contains("@S4") == true) rawBody = rawBody.Replace("\"@S4\"", (await api.StudentIdAsync("ST-400")).ToString());
        if (rawBody?.Contains("@E2") == true) rawBody = rawBody.Replace("\"@E2\"", (await api.EquipmentIdAsync("EQ-002")).ToString());
        rawBody = rawBody?.Replace("@DUE", FixedClock.D.AddDays(2).ToString("yyyy-MM-dd"));
        await api.SendAsync(new(method), route, (HttpStatusCode)status, rawBody: rawBody);
    }

    [Theory, Trait("Scenario", "TC6-E03")]
    [InlineData("restricted", false, 409)]
    [InlineData("unavailable", true, 409)]
    [InlineData("missing-student", false, 404)]
    [InlineData("missing-item", true, 404)]
    [InlineData("today", false, 400)]
    public async Task E03_Business_and_reference_rejections_preserve_all_rows(string kind, bool batch, int status)
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var studentId = kind == "missing-student" ? 999999 : await api.StudentIdAsync(kind == "restricted" ? "ST-200" : "ST-400");
        var itemId = kind == "missing-item" ? 999999 : await api.EquipmentIdAsync(kind == "unavailable" ? "EQ-001" : "EQ-002");
        var second = await api.EquipmentIdAsync("EQ-006");
        var due = kind == "today" ? FixedClock.D : FixedClock.D.AddDays(2);
        if (batch)
            await api.SendAsync(HttpMethod.Post, "/api/v1/checkout-requests", (HttpStatusCode)status, new { studentId, equipmentIds = new[] { itemId, second }, expectedReturnDate = due });
        else
            await api.SendAsync(HttpMethod.Post, "/api/v1/borrowings", (HttpStatusCode)status, new { studentId, equipmentId = itemId, expectedReturnDate = due });
    }

    [Fact, Trait("Scenario", "TC6-E04")]
    public async Task E04_Second_insert_fault_proves_first_write_was_visible_and_all_application_rows_rollback()
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var studentId = await api.StudentIdAsync("ST-400");
        var items = new[] { await api.EquipmentIdAsync("EQ-002"), await api.EquipmentIdAsync("EQ-006") };
        var before = await scenario.SnapshotAsync();
        await DatabaseProbe.InstallSecondInsertFaultAsync(api);
        try
        {
            await api.SendAsync(HttpMethod.Post, "/api/v1/checkout-requests", HttpStatusCode.InternalServerError,
                new { studentId, equipmentIds = items, expectedReturnDate = FixedClock.D.AddDays(2) });
            await using var connection = await scenario.OpenFreshAsync();
            await using var command = new NpgsqlCommand("SELECT last_value FROM lab6_fault_probe", connection);
            var probe = (long)(await command.ExecuteScalarAsync())!;
            Assert.Equal(3, probe);
            var after = await scenario.SnapshotAsync();
            ApiCheck.Unchanged(before, after);
            output.WriteLine("DATABASE " + JsonSerializer.Serialize(new { kind = "second INSERT fault; first INSERT verified visible inside transaction", probe, before, after }));
        }
        finally { await DatabaseProbe.RemoveFaultAsync(api); }
    }

    [Theory, Trait("Scenario", "TC6-E03")]
    [InlineData("student-fk", "23503", "FK_Borrowings_Students_StudentId")]
    [InlineData("equipment-fk", "23503", "FK_Borrowings_Equipment_EquipmentId")]
    [InlineData("date", "23514", "CK_Borrowings_ExpectedAfterCheckout")]
    [InlineData("return-state", "23514", "CK_Borrowings_ReturnStatus")]
    public async Task E03_Direct_PostgreSQL_bypass_still_enforces_foreign_keys_and_date_status_checks(string kind, string sqlState, string constraint)
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var studentId = kind == "student-fk" ? 999999 : await api.StudentIdAsync("ST-400");
        var itemId = kind == "equipment-fk" ? 999999 : await api.EquipmentIdAsync("EQ-002");
        await DatabaseProbe.RejectedAsync(scenario, output, """
            INSERT INTO "Borrowings" ("StudentId","EquipmentId","DateBorrowed","ExpectedReturnDate","ActualReturnDate","Status")
            VALUES (@student,@item,@d,@due,@returned,'Active')
            """, sqlState, constraint,
            new NpgsqlParameter("student", studentId), new NpgsqlParameter("item", itemId),
            new NpgsqlParameter("d", FixedClock.D),
            new NpgsqlParameter("due", kind == "date" ? FixedClock.D : FixedClock.D.AddDays(2)),
            new NpgsqlParameter("returned", NpgsqlTypes.NpgsqlDbType.Date) { Value = kind == "return-state" ? FixedClock.D : DBNull.Value });
    }

    [Fact, Trait("Scenario", "TC6-E05")]
    public async Task E05_Stale_checkout_conflicts_and_database_rejects_second_active_item_holder()
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var itemId = await api.EquipmentIdAsync("EQ-002");
        var secondId = await api.EquipmentIdAsync("EQ-006");
        var firstStudent = await api.StudentIdAsync("ST-400");
        var staleStudent = await api.StudentIdAsync("ST-100");
        Assert.True((await api.GetAsync($"/api/v1/equipment/{itemId}")).GetProperty("isAvailable").GetBoolean());
        using var independentClient = new ApiFactory(scenario.ConnectionString);
        using var http = independentClient.CreateClient();
        var other = new ApiCheck(scenario, output, http);
        var before = await scenario.SnapshotAsync();
        var created = await other.SendAsync(HttpMethod.Post, "/api/v1/borrowings", HttpStatusCode.Created,
            new { studentId = firstStudent, equipmentId = itemId, expectedReturnDate = FixedClock.D.AddDays(2) });
        var saved = await scenario.SnapshotAsync();
        BorrowingWorkflowTests.AssertNewCheckout(before, saved, firstStudent, new[] { itemId }, new[] { created.GetProperty("id").GetInt32() });
        await api.SendAsync(HttpMethod.Post, "/api/v1/borrowings", HttpStatusCode.Conflict,
            new { studentId = staleStudent, equipmentId = itemId, expectedReturnDate = FixedClock.D.AddDays(2) });
        await api.SendAsync(HttpMethod.Post, "/api/v1/checkout-requests", HttpStatusCode.Conflict,
            new { studentId = staleStudent, equipmentIds = new[] { itemId, secondId }, expectedReturnDate = FixedClock.D.AddDays(2) });
        await DatabaseProbe.RejectedAsync(scenario, output, """
            INSERT INTO "Borrowings" ("StudentId","EquipmentId","DateBorrowed","ExpectedReturnDate","Status")
            VALUES (@student,@item,@d,@d+2,'Active')
            """, PostgresErrorCodes.UniqueViolation, "IX_Borrowings_ActiveEquipment", new("student", staleStudent), new("item", itemId), new("d", FixedClock.D));
        var after = await scenario.SnapshotAsync();
        ApiCheck.Unchanged(saved, after);
        Assert.Single(after.GetProperty("borrowings").EnumerateArray(), x => x.GetProperty("EquipmentId").GetInt32() == itemId && x.GetProperty("Status").GetString() == "Active");
        Assert.True(ApiCheck.Row(after, "equipment", secondId).GetProperty("IsAvailable").GetBoolean());
    }

    [Fact, Trait("Scenario", "TC6-E06")]
    public async Task E06_Clear_optional_fields_and_reject_blank_duplicate_or_protected_updates_without_history_changes()
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var studentId = await api.StudentIdAsync("ST-100");
        var itemId = await api.EquipmentIdAsync("EQ-001");
        await api.SendAsync(HttpMethod.Put, $"/api/v1/students/{studentId}", HttpStatusCode.OK, new { studentNumber = "ST-100", fullName = "Ada", contact = "Contact to clear" });
        await api.SendAsync(HttpMethod.Put, $"/api/v1/equipment/{itemId}", HttpStatusCode.OK, new { equipmentCode = "EQ-001", name = "Camera", description = "Description to clear" });
        var beforeStudent = await scenario.SnapshotAsync();
        var student = await api.SendAsync(HttpMethod.Put, $"/api/v1/students/{studentId}", HttpStatusCode.OK, new { studentNumber = "ST-100", fullName = "Ada", contact = (string?)null });
        Assert.Equal(JsonValueKind.Null, student.GetProperty("contact").ValueKind);
        var beforeItem = await scenario.SnapshotAsync();
        ApiCheck.OnlyRowChanged(beforeStudent, beforeItem, "students", studentId);
        Assert.Equal(JsonValueKind.Null, ApiCheck.Row(beforeItem, "students", studentId).GetProperty("Contact").ValueKind);
        var item = await api.SendAsync(HttpMethod.Put, $"/api/v1/equipment/{itemId}", HttpStatusCode.OK, new { equipmentCode = "EQ-001", name = "Camera", description = (string?)null });
        Assert.Equal(JsonValueKind.Null, item.GetProperty("description").ValueKind);
        Assert.False(item.GetProperty("isAvailable").GetBoolean());
        var cleared = await scenario.SnapshotAsync();
        ApiCheck.OnlyRowChanged(beforeItem, cleared, "equipment", itemId);
        Assert.Equal(JsonValueKind.Null, ApiCheck.Row(cleared, "equipment", itemId).GetProperty("Description").ValueKind);
        await api.SendAsync(HttpMethod.Put, $"/api/v1/students/{studentId}", HttpStatusCode.BadRequest, new { studentNumber = "ST-100", fullName = " ", contact = (string?)null });
        await api.SendAsync(HttpMethod.Put, $"/api/v1/students/{studentId}", HttpStatusCode.Conflict, new { studentNumber = " st-200 ", fullName = "Ada", contact = (string?)null });
        await api.SendAsync(HttpMethod.Put, $"/api/v1/equipment/{itemId}", HttpStatusCode.BadRequest, new { equipmentCode = "EQ-001", name = " ", description = (string?)null });
        await api.SendAsync(HttpMethod.Put, $"/api/v1/equipment/{itemId}", HttpStatusCode.Conflict, new { equipmentCode = " eq-002 ", name = "Camera", description = (string?)null });
        await api.SendAsync(HttpMethod.Put, $"/api/v1/equipment/{itemId}", HttpStatusCode.BadRequest, new { equipmentCode = "EQ-001", name = "Camera", description = (string?)null, isAvailable = true });
        ApiCheck.Unchanged(cleared, await scenario.SnapshotAsync());
    }
}
