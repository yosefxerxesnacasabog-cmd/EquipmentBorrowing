using System.Net;
using System.Text.Json;
using EquipmentBorrowing.IntegrationTests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace EquipmentBorrowing.IntegrationTests;

public sealed class PersistenceRestartTests(ITestOutputHelper output)
{
    [Fact, Trait("Scenario", "TC6-E08")]
    public async Task E08_Fresh_contexts_and_an_actual_API_process_restart_preserve_created_records_and_returned_history()
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var student = await api.SendAsync(HttpMethod.Post, "/api/v1/students", HttpStatusCode.Created,
            new { studentNumber = "RESTART-ST", fullName = "Restart Student", contact = "Fictitious test contact" });
        var item = await api.SendAsync(HttpMethod.Post, "/api/v1/equipment", HttpStatusCode.Created,
            new { equipmentCode = "RESTART-EQ", name = "Restart Equipment", description = "Fictitious test item" });
        var studentId = student.GetProperty("id").GetInt32();
        var itemId = item.GetProperty("id").GetInt32();
        var loan = await api.SendAsync(HttpMethod.Post, "/api/v1/borrowings", HttpStatusCode.Created,
            new { studentId, equipmentId = itemId, expectedReturnDate = FixedClock.D.AddDays(2) });
        var loanId = loan.GetProperty("id").GetInt32();
        // This context is newly created, and disposed before the next operation.
        await using (var fresh = scenario.NewContext())
        {
            var savedStudent = await fresh.Students.AsNoTracking().SingleAsync(x => x.Id == studentId);
            var savedItem = await fresh.Equipment.AsNoTracking().SingleAsync(x => x.Id == itemId);
            var savedLoan = await fresh.Borrowings.AsNoTracking().SingleAsync(x => x.Id == loanId);
            Assert.Equal("RESTART-ST", savedStudent.StudentNumber);
            Assert.Equal("Restart Student", savedStudent.Name);
            Assert.Equal("Fictitious test contact", savedStudent.Contact);
            Assert.Equal("RESTART-EQ", savedItem.Identifier);
            Assert.False(savedItem.IsAvailable);
            Assert.Equal(studentId, savedLoan.StudentId);
            Assert.Equal(itemId, savedLoan.EquipmentId);
            Assert.Equal(FixedClock.D.ToDateTime(TimeOnly.MinValue), savedLoan.DateBorrowed);
        }
        var returned = await api.SendAsync(HttpMethod.Post, $"/api/v1/borrowings/{loanId}/return", HttpStatusCode.OK, new { });
        await using (var fresh = scenario.NewContext())
        {
            var savedLoan = await fresh.Borrowings.AsNoTracking().SingleAsync(x => x.Id == loanId);
            var savedItem = await fresh.Equipment.AsNoTracking().SingleAsync(x => x.Id == itemId);
            Assert.Equal(studentId, savedLoan.StudentId);
            Assert.Equal(itemId, savedLoan.EquipmentId);
            Assert.Equal("Returned", savedLoan.Status.ToString());
            Assert.Equal(FixedClock.D.ToDateTime(TimeOnly.MinValue), savedLoan.ActualReturnDate);
            Assert.True(savedItem.IsAvailable);
            Assert.Equal("Restart Equipment", savedItem.Name);
            Assert.Equal("Fictitious test item", savedItem.Description);
        }
        var persisted = await scenario.SnapshotAsync();
        BorrowingWorkflowTests.AssertLoanMatchesRows(returned, persisted);
        int firstPid;
        // The separate production API process reads saved fixed-date rows only;
        // mutation dates above used the controlled in-process clock.
        await using (var process = await ApiProcess.StartAsync(scenario.ConnectionString, output))
        {
            firstPid = process.Id;
            var actual = new ApiCheck(scenario, output, process.Client);
            ApiCheck.Unchanged(returned, await actual.GetAsync($"/api/v1/borrowings/{loanId}"));
        }
        await using (var restarted = await ApiProcess.StartAsync(scenario.ConnectionString, output))
        {
            Assert.NotEqual(firstPid, restarted.Id);
            var actual = new ApiCheck(scenario, output, restarted.Client);
            ApiCheck.Unchanged(student, await actual.GetAsync($"/api/v1/students/{studentId}"));
            var refreshedItem = await actual.GetAsync($"/api/v1/equipment/{itemId}");
            ApiCheck.Unchanged(item, refreshedItem);
            Assert.True(refreshedItem.GetProperty("isAvailable").GetBoolean());
            ApiCheck.Unchanged(returned, await actual.GetAsync($"/api/v1/borrowings/{loanId}"));
            var history = await actual.GetAsync($"/api/v1/students/{studentId}/borrowings");
            var onlyLoan = Assert.Single(history.EnumerateArray());
            Assert.Equal(loanId, onlyLoan.GetProperty("id").GetInt32());
            Assert.Equal("Returned", onlyLoan.GetProperty("status").GetString());
            BorrowingWorkflowTests.AssertLoanMatchesRows(onlyLoan, await scenario.SnapshotAsync());
        }
        ApiCheck.Unchanged(persisted, await scenario.SnapshotAsync());
        output.WriteLine("DATABASE " + JsonSerializer.Serialize(new { kind = "actual restart readback through new process and fresh independent PostgreSQL connection", persisted, after = await scenario.SnapshotAsync() }));
    }
}
