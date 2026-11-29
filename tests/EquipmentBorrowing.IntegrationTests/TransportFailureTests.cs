using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EquipmentBorrowing.Application.Interfaces;
using EquipmentBorrowing.Desktop.Api;
using EquipmentBorrowing.IntegrationTests.Fixtures;
using Xunit.Abstractions;

namespace EquipmentBorrowing.IntegrationTests;

// Compile-links the actual production ApiTransport source, not a rewritten
// imitation. Controlled handlers prove client behavior; PostgreSQL observations
// and real API requests separately support claims about saved application rows.
public sealed class TransportFailureTests(ITestOutputHelper output)
{
    [Fact, Trait("Scenario", "TC6-E07")]
    public async Task E07a_Unreachable_transport_has_no_HTTP_response_and_is_distinct_from_server_status()
    {
        var attempts = 0;
        using var http = new HttpClient(new Handler((_, _) =>
        {
            attempts++;
            throw new HttpRequestException("Controlled connection refusal");
        })) { BaseAddress = new Uri("http://example.invalid/api/v1/") };
        var transport = new ApiTransport(http);
        var error = await Assert.ThrowsAsync<StorageException>(() => transport.ReadAsync<JsonElement>("equipment"));
        Assert.Contains("Cannot reach the API", error.Message);
        Assert.DoesNotContain("500", error.Message);
        Assert.Equal(1, attempts);
        output.WriteLine("TRANSPORT " + JsonSerializer.Serialize(new { mechanism = "controlled handler throws HttpRequestException before HTTP response", httpStatus = (int?)null, attempts, feedback = error.Message, scope = "Client transport behavior only; no database mutation or rollback claimed." }));
    }

    [Fact, Trait("Scenario", "TC6-E07")]
    public async Task E07b_Reachable_API_fault_returns_safe_500_and_client_reports_server_failure_without_partial_rows()
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var studentId = await api.StudentIdAsync("ST-400");
        var items = new[] { await api.EquipmentIdAsync("EQ-002"), await api.EquipmentIdAsync("EQ-006") };
        var before = await scenario.SnapshotAsync();
        await DatabaseProbe.InstallSecondInsertFaultAsync(api);
        try
        {
            var statuses = new List<int>();
            using var http = new HttpClient(new Handler(async (request, token) =>
            {
                var response = await ForwardAsync(scenario.Client, request, token);
                statuses.Add((int)response.StatusCode);
                var body = await response.Content.ReadAsStringAsync(token);
                output.WriteLine("CAPTURE " + JsonSerializer.Serialize(new
                {
                    method = request.Method.Method, route = request.RequestUri!.AbsolutePath,
                    request = new { studentId, equipmentIds = items, expectedReturnDate = FixedClock.D.AddDays(2) },
                    expectedStatus = 500, observedStatus = (int)response.StatusCode,
                    response = JsonDocument.Parse(body).RootElement.Clone(), before, after = await scenario.SnapshotAsync()
                }));
                Assert.DoesNotContain("SENSITIVE-FAULT-MARKER", body);
                Assert.DoesNotContain("Npgsql", body);
                Assert.DoesNotContain("Password=", body);
                using var parsed = JsonDocument.Parse(body);
                Assert.Equal(new[] { "code", "message" }, parsed.RootElement.EnumerateObject().Select(x => x.Name).Order());
                return response;
            })) { BaseAddress = new Uri("http://test/api/v1/") };
            var transport = new ApiTransport(http);
            var result = await transport.WriteAsync(HttpMethod.Post, "checkout-requests", new { studentId, equipmentIds = items, expectedReturnDate = FixedClock.D.AddDays(2) });
            Assert.False(result.Succeeded);
            Assert.Equal(WriteFailure.Server, result.Failure);
            Assert.False(result.RefreshRequired);
            Assert.DoesNotContain("Cannot reach", result.Message);
            Assert.DoesNotContain("unknown", result.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(new[] { 500 }, statuses);
            ApiCheck.Unchanged(before, await scenario.SnapshotAsync());
            output.WriteLine("TRANSPORT " + JsonSerializer.Serialize(new { mechanism = "production transport receives real API pipeline 500 from PostgreSQL second-insert fault", statuses, failure = result.Failure.ToString(), feedback = result.Message }));
        }
        finally { await DatabaseProbe.RemoveFaultAsync(api); }
    }

    [Theory, Trait("Scenario", "TC6-E07")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task E07c_Lost_ack_is_unknown_no_retry_until_readback_and_actual_PG_state_is_checked(bool commitBeforeLosingAcknowledgement)
    {
        await using var scenario = await Scenario.CreateAsync();
        var api = new ApiCheck(scenario, output);
        var studentId = await api.StudentIdAsync("ST-400");
        var itemId = await api.EquipmentIdAsync("EQ-002");
        var before = await scenario.SnapshotAsync();
        var wireWrites = 0;
        var reads = 0;
        var receivedStatuses = new List<int>();
        using var http = new HttpClient(new Handler(async (request, token) =>
        {
            if (request.Method == HttpMethod.Get)
            {
                reads++;
                var response = await ForwardAsync(scenario.Client, request, token);
                receivedStatuses.Add((int)response.StatusCode);
                return response;
            }
            wireWrites++;
            if (wireWrites == 1)
            {
                if (commitBeforeLosingAcknowledgement)
                {
                    using var committed = await ForwardAsync(scenario.Client, request, token);
                    Assert.Equal(HttpStatusCode.Created, committed.StatusCode);
                    // The controlled proxy observes completion; the production
                    // transport never receives this response or its status.
                }
                throw new HttpRequestException("Controlled acknowledgement loss");
            }
            var retried = await ForwardAsync(scenario.Client, request, token);
            receivedStatuses.Add((int)retried.StatusCode);
            return retried;
        })) { BaseAddress = new Uri("http://test/api/v1/") };
        var transport = new ApiTransport(http);
        var payload = new { studentId, equipmentId = itemId, expectedReturnDate = FixedClock.D.AddDays(2) };
        var unknown = await transport.WriteAsync(HttpMethod.Post, "borrowings", payload);
        Assert.False(unknown.Succeeded);
        Assert.Equal(WriteFailure.Unknown, unknown.Failure);
        Assert.True(unknown.RefreshRequired);
        Assert.Contains("unknown", unknown.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(receivedStatuses);
        Assert.Equal(1, wireWrites);
        var blocked = await transport.WriteAsync(HttpMethod.Post, "borrowings", payload);
        Assert.Equal(WriteFailure.Unknown, blocked.Failure);
        Assert.Contains("Refresh", blocked.Message);
        Assert.Equal(1, wireWrites);

        // Independent persistence read happens before any subsequent client read
        // or staff-directed retry. Both possible actual outcomes are exercised.
        var checkedState = await scenario.SnapshotAsync();
        if (commitBeforeLosingAcknowledgement)
        {
            var persistedLoan = Assert.Single(checkedState.GetProperty("borrowings").EnumerateArray(), x => x.GetProperty("StudentId").GetInt32() == studentId);
            BorrowingWorkflowTests.AssertNewCheckout(before, checkedState, studentId, new[] { itemId }, new[] { persistedLoan.GetProperty("Id").GetInt32() });
        }
        else ApiCheck.Unchanged(before, checkedState);
        var history = await transport.ReadAsync<JsonElement>($"students/{studentId}/borrowings");
        Assert.Equal(commitBeforeLosingAcknowledgement ? 1 : 0, history.GetArrayLength());
        Assert.Equal(1, reads);
        Assert.Equal(1, wireWrites);
        if (!commitBeforeLosingAcknowledgement)
        {
            // After verified non-commit, staff explicitly decide to issue again.
            var retry = await transport.WriteAsync(HttpMethod.Post, "borrowings", payload);
            Assert.True(retry.Succeeded);
            Assert.Equal(2, wireWrites);
        }
        var final = await scenario.SnapshotAsync();
        var finalLoan = Assert.Single(final.GetProperty("borrowings").EnumerateArray(), x => x.GetProperty("StudentId").GetInt32() == studentId);
        BorrowingWorkflowTests.AssertNewCheckout(before, final, studentId, new[] { itemId }, new[] { finalLoan.GetProperty("Id").GetInt32() });
        output.WriteLine("TRANSPORT " + JsonSerializer.Serialize(new
        {
            mechanism = "controlled acknowledgement-loss proxy around real API and PostgreSQL",
            commitBeforeLosingAcknowledgement, feedback = unknown.Message, reads, wireWrites,
            receivedStatuses, before, independentReadBeforeFurtherAction = checkedState, final,
            scope = "Simulated response loss, actual PostgreSQL all-or-none state; no claim of physically interrupted database commit."
        }));
    }

    private static async Task<HttpResponseMessage> ForwardAsync(HttpClient target, HttpRequestMessage request, CancellationToken token)
    {
        using var forwarded = new HttpRequestMessage(request.Method, request.RequestUri!.PathAndQuery);
        if (request.Content is not null)
        {
            forwarded.Content = new ByteArrayContent(await request.Content.ReadAsByteArrayAsync(token));
            foreach (var header in request.Content.Headers)
                forwarded.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }
        return await target.SendAsync(forwarded, token);
    }

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => send(request, token);
    }
}
