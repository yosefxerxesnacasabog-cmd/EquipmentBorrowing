using System.Globalization;
using System.Text.Json;

namespace EquipmentBorrowing.IntegrationTests.Fixtures;

// Validates the OpenAPI 3.0 schema vocabulary actually used by this contract.
// This is not a general-purpose JSON Schema/OpenAPI conformance implementation.
internal static class OpenApiContract
{
    private static readonly Lazy<JsonElement> document = new(() =>
    {
        using var parsed = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "src/EquipmentBorrowing.Api/openapi.json")));
        return parsed.RootElement.Clone();
    });

    internal static JsonElement Document => document.Value;

    internal static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "EquipmentBorrowing.slnx"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Contract checks need a repository checkout.");
    }

    public static void AssertExchange(HttpMethod method, string route, int status, object? body, JsonElement response)
    {
        JsonElement? operation = null;
        var segments = route.Split('?')[0].Split('/');
        foreach (var path in Document.GetProperty("paths").EnumerateObject())
        {
            var template = path.Name.Split('/');
            if (template.Length == segments.Length && template.Zip(segments).All(pair => pair.First.StartsWith('{') || pair.First == pair.Second)
                && path.Value.TryGetProperty(method.Method.ToLowerInvariant(), out var found))
            { operation = found; break; }
        }
        if (operation is null)
        {
            if (status >= 400) AssertSchema(response, Document.GetProperty("components").GetProperty("schemas").GetProperty("Error"));
            return; // Unknown route/method has no resource operation entry.
        }
        var responses = operation.Value.GetProperty("responses");
        Assert.True(responses.TryGetProperty(status.ToString(CultureInfo.InvariantCulture), out var contract), $"Undocumented status {status} for {method} {route}");
        AssertSchema(response, contract.GetProperty("content").GetProperty("application/json").GetProperty("schema"));
        if (status < 400 && body is not null && operation.Value.TryGetProperty("requestBody", out var request))
            AssertSchema(JsonSerializer.SerializeToElement(body), request.GetProperty("content").GetProperty("application/json").GetProperty("schema"));
    }

    internal static void AssertSchema(JsonElement value, JsonElement schema)
    {
        if (schema.TryGetProperty("$ref", out var reference))
        {
            var key = reference.GetString()!.Split('/').Last();
            AssertSchema(value, Document.GetProperty("components").GetProperty("schemas").GetProperty(key));
            return;
        }
        if (value.ValueKind == JsonValueKind.Null && schema.TryGetProperty("nullable", out var nullable) && nullable.GetBoolean()) return;
        switch (schema.GetProperty("type").GetString())
        {
            case "object":
                Assert.Equal(JsonValueKind.Object, value.ValueKind);
                var properties = schema.GetProperty("properties");
                if (schema.TryGetProperty("required", out var required))
                    foreach (var key in required.EnumerateArray()) Assert.True(value.TryGetProperty(key.GetString()!, out _), $"Required field {key} is missing.");
                foreach (var property in value.EnumerateObject())
                {
                    if (properties.TryGetProperty(property.Name, out var child)) AssertSchema(property.Value, child);
                    else if (schema.TryGetProperty("additionalProperties", out var extra)) Assert.NotEqual(JsonValueKind.False, extra.ValueKind);
                }
                break;
            case "array":
                Assert.Equal(JsonValueKind.Array, value.ValueKind);
                if (schema.TryGetProperty("minItems", out var minimum)) Assert.True(value.GetArrayLength() >= minimum.GetInt32());
                if (schema.TryGetProperty("uniqueItems", out var unique) && unique.GetBoolean()) Assert.Equal(value.GetArrayLength(), value.EnumerateArray().Select(x => x.GetRawText()).Distinct().Count());
                foreach (var element in value.EnumerateArray()) AssertSchema(element, schema.GetProperty("items"));
                break;
            case "integer":
                Assert.Equal(JsonValueKind.Number, value.ValueKind);
                Assert.True(value.TryGetInt32(out _));
                break;
            case "boolean":
                Assert.True(value.ValueKind is JsonValueKind.True or JsonValueKind.False);
                break;
            case "string":
                Assert.Equal(JsonValueKind.String, value.ValueKind);
                if (schema.TryGetProperty("format", out var format) && format.GetString() == "date")
                    Assert.True(DateOnly.TryParseExact(value.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _));
                break;
            default: throw new InvalidOperationException("Add explicit validation before using an unsupported contract schema type.");
        }
        if (schema.TryGetProperty("enum", out var choices)) Assert.Contains(choices.EnumerateArray(), x => x.GetRawText() == value.GetRawText());
    }
}
