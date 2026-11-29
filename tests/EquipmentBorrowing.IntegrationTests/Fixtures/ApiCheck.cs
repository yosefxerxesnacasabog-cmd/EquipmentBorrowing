using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using Xunit.Abstractions;

namespace EquipmentBorrowing.IntegrationTests.Fixtures;

internal sealed class ApiCheck(Scenario scenario, ITestOutputHelper output, HttpClient? client = null)
{
    public async Task<JsonElement> SendAsync(HttpMethod method, string route, HttpStatusCode expected, object? body = null, string? rawBody = null)
    {
        var before = await scenario.SnapshotAsync();
        using var request = new HttpRequestMessage(method, route);
        if (rawBody is not null) request.Content = new StringContent(rawBody, System.Text.Encoding.UTF8, "application/json");
        else if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await (client ?? scenario.Client).SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(text);
        var value = document.RootElement.Clone();
        var after = await scenario.SnapshotAsync();
        output.WriteLine("CAPTURE " + JsonSerializer.Serialize(new
        {
            method = method.Method, route, request = rawBody is null ? body : rawBody,
            expectedStatus = (int)expected, observedStatus = (int)response.StatusCode,
            location = response.Headers.Location?.ToString(), response = value, before, after
        }));
        Assert.Equal(expected, response.StatusCode);
        Assert.StartsWith("application/json", response.Content.Headers.ContentType?.MediaType);
        OpenApiContract.AssertExchange(method, route, (int)response.StatusCode, body, value);
        if (method == HttpMethod.Get || (int)expected >= 400) Unchanged(before, after);
        if ((int)expected >= 400)
        {
            Assert.Equal(new[] { "code", "message" }, value.EnumerateObject().Select(x => x.Name).Order().ToArray());
            Assert.False(string.IsNullOrWhiteSpace(value.GetProperty("code").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(value.GetProperty("message").GetString()));
            Assert.DoesNotContain("Npgsql", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("SENSITIVE-FAULT-MARKER", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Password=", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("StackTrace", text, StringComparison.OrdinalIgnoreCase);
        }
        if (expected == HttpStatusCode.Created && route == "/api/v1/checkout-requests")
        {
            // The published batch contract returns a collection, not one resource
            // Location. Single-resource creation still requires Location below.
            Assert.Null(response.Headers.Location);
            Assert.Equal(JsonValueKind.Array, value.GetProperty("borrowings").ValueKind);
        }
        else if (expected == HttpStatusCode.Created)
        {
            var resource = route.Split('/').Last();
            var location = response.Headers.Location;
            Assert.NotNull(location);
            Assert.Equal($"/api/v1/{resource}/{value.GetProperty("id").GetInt32()}", location.ToString());
        }
        return value;
    }

    public Task<JsonElement> GetAsync(string route) => SendAsync(HttpMethod.Get, route, HttpStatusCode.OK);

    public async Task<int> StudentIdAsync(string number) =>
        Assert.Single((await GetAsync("/api/v1/students")).EnumerateArray(),
            x => x.GetProperty("studentNumber").GetString() == number).GetProperty("id").GetInt32();

    public async Task<int> EquipmentIdAsync(string code) =>
        Assert.Single((await GetAsync("/api/v1/equipment")).EnumerateArray(),
            x => x.GetProperty("equipmentCode").GetString() == code).GetProperty("id").GetInt32();

    public async Task SetupSqlAsync(string sql)
    {
        await using var connection = await scenario.OpenFreshAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    public static void Unchanged(JsonElement before, JsonElement after) =>
        Assert.Equal(before.GetRawText(), after.GetRawText());

    public static JsonElement Row(JsonElement snapshot, string table, int id) =>
        Assert.Single(snapshot.GetProperty(table).EnumerateArray(), x => x.GetProperty("Id").GetInt32() == id);

    public static void OnlyRowChanged(JsonElement before, JsonElement after, string table, int id)
    {
        foreach (var name in new[] { "students", "equipment", "borrowings" })
        {
            if (name != table)
                Assert.Equal(before.GetProperty(name).GetRawText(), after.GetProperty(name).GetRawText());
            else
            {
                Assert.Equal(before.GetProperty(name).GetArrayLength(), after.GetProperty(name).GetArrayLength());
                Assert.Equal(before.GetProperty(name).EnumerateArray().Where(x => x.GetProperty("Id").GetInt32() != id).Select(x => x.GetRawText()),
                    after.GetProperty(name).EnumerateArray().Where(x => x.GetProperty("Id").GetInt32() != id).Select(x => x.GetRawText()));
            }
        }
    }

    public static void OnlyRowAdded(JsonElement before, JsonElement after, string table, int id)
    {
        foreach (var name in new[] { "students", "equipment", "borrowings" })
        {
            if (name != table)
                Assert.Equal(before.GetProperty(name).GetRawText(), after.GetProperty(name).GetRawText());
            else
            {
                Assert.Equal(before.GetProperty(name).GetArrayLength() + 1, after.GetProperty(name).GetArrayLength());
                Assert.Equal(before.GetProperty(name).EnumerateArray().Select(x => x.GetRawText()),
                    after.GetProperty(name).EnumerateArray().Where(x => x.GetProperty("Id").GetInt32() != id).Select(x => x.GetRawText()));
                Row(after, name, id);
            }
        }
    }
}
