using System.Text.Json;
using System.Text.Json.Nodes;
using EquipmentBorrowing.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace EquipmentBorrowing.IntegrationTests;

public sealed class OpenApiConsistencyTests(ITestOutputHelper output)
{
    [Fact]
    public async Task Served_contract_matches_checked_in_document_and_all_sixteen_registered_method_route_pairs()
    {
        await using var scenario = await Scenario.CreateAsync();
        using var factory = new ApiFactory(scenario.ConnectionString);
        using var client = factory.CreateClient();
        var served = await new ApiCheck(scenario, output, client).GetAsync("/openapi/v1.json");
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(served.GetRawText()), JsonNode.Parse(OpenApiContract.Document.GetRawText())));
        Assert.Equal("3.0.3", served.GetProperty("openapi").GetString());
        var expected = new[]
        {
            ("API-01","GET","/api/v1/equipment"), ("API-02","GET","/api/v1/students"),
            ("API-03","GET","/api/v1/students/{id}"), ("API-04","POST","/api/v1/students"),
            ("API-05","PUT","/api/v1/students/{id}"), ("API-06","PATCH","/api/v1/students/{id}/eligibility"),
            ("API-07","GET","/api/v1/equipment/{id}"), ("API-08","POST","/api/v1/equipment"),
            ("API-09","PUT","/api/v1/equipment/{id}"), ("API-10","POST","/api/v1/borrowings"),
            ("API-11","POST","/api/v1/checkout-requests"), ("API-12","POST","/api/v1/borrowings/{id}/return"),
            ("API-13","GET","/api/v1/borrowings/{id}"), ("API-14","GET","/api/v1/borrowings"),
            ("API-15","GET","/api/v1/students/{id}/borrowings"), ("API-16","GET","/api/v1/equipment/{id}/borrowings")
        };
        var operations = served.GetProperty("paths").EnumerateObject().SelectMany(path =>
            path.Value.EnumerateObject().Select(op => (op.Value.GetProperty("operationId").GetString()!, op.Name.ToUpperInvariant(), path.Name))).ToArray();
        Assert.Equal(expected.OrderBy(x => x.Item1), operations.OrderBy(x => x.Item1));
        var registered = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(x => x.RoutePattern.RawText!.StartsWith("/api/v1/"))
            .SelectMany(endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Select(method => (method, endpoint.RoutePattern.RawText!))).ToArray();
        Assert.Equal(expected.Select(x => (x.Item2,x.Item3)).OrderBy(x => x), registered.OrderBy(x => x));
        output.WriteLine("CONTRACT " + JsonSerializer.Serialize(new { result = "served JSON equals checked-in OpenAPI; all 16 required methods/routes exactly match real endpoint metadata", operationCount = operations.Length, registeredCount = registered.Length }));
    }

    [Fact]
    public void Required_fields_nulls_query_enums_statuses_and_Location_headers_match_published_contract()
    {
        var doc = OpenApiContract.Document;
        var schemas = doc.GetProperty("components").GetProperty("schemas");
        var required = new Dictionary<string,string[]>
        {
            ["Student"]=["id","studentNumber","fullName","isEligible"],
            ["Equipment"]=["id","equipmentCode","name","isAvailable"],
            ["StudentCreate"]=["studentNumber","fullName"], ["StudentUpdate"]=["studentNumber","fullName","contact"],
            ["EquipmentCreate"]=["equipmentCode","name"], ["EquipmentUpdate"]=["equipmentCode","name","description"],
            ["Eligibility"]=["isEligible"], ["Checkout"]=["studentId","equipmentId","expectedReturnDate"],
            ["Batch"]=["studentId","equipmentIds","expectedReturnDate"], ["BatchResult"]=["borrowings"],
            ["Borrowing"]=["id","studentId","equipmentId","borrowedDate","expectedReturnDate","returnedDate","status","student","equipment"],
            ["Error"]=["code","message"], ["Return"]=[]
        };
        foreach (var (name, fields) in required)
        {
            var schema = schemas.GetProperty(name);
            Assert.Equal(fields.Order(), schema.GetProperty("required").EnumerateArray().Select(x => x.GetString()).Order());
            Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
        }
        foreach (var name in new[] { "Student", "StudentCreate", "StudentUpdate" }) Assert.True(schemas.GetProperty(name).GetProperty("properties").GetProperty("contact").GetProperty("nullable").GetBoolean());
        foreach (var name in new[] { "Equipment", "EquipmentCreate", "EquipmentUpdate" }) Assert.True(schemas.GetProperty(name).GetProperty("properties").GetProperty("description").GetProperty("nullable").GetBoolean());
        var borrowing = schemas.GetProperty("Borrowing").GetProperty("properties");
        Assert.True(borrowing.GetProperty("returnedDate").GetProperty("nullable").GetBoolean());
        Assert.Equal(new[] { "Active", "Returned" }, borrowing.GetProperty("status").GetProperty("enum").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(2, schemas.GetProperty("Batch").GetProperty("properties").GetProperty("equipmentIds").GetProperty("minItems").GetInt32());
        Assert.True(schemas.GetProperty("Batch").GetProperty("properties").GetProperty("equipmentIds").GetProperty("uniqueItems").GetBoolean());
        foreach (var path in doc.GetProperty("paths").EnumerateObject())
        foreach (var op in path.Value.EnumerateObject())
        {
            var id = op.Value.GetProperty("operationId").GetString()!;
            var expected = id switch
            {
                "API-01" or "API-02" or "API-14" => new[] { "200","400","500" },
                "API-03" or "API-06" or "API-07" or "API-13" or "API-15" or "API-16" => ["200","400","404","500"],
                "API-04" or "API-08" => ["201","400","409","500"],
                "API-10" or "API-11" => ["201","400","404","409","500"],
                _ => ["200","400","404","409","500"]
            };
            var responses = op.Value.GetProperty("responses");
            Assert.Equal(expected.Order(), responses.EnumerateObject().Select(x => x.Name).Order());
            foreach (var status in expected.Where(x => int.Parse(x) >= 400))
                Assert.Equal("#/components/schemas/Error", responses.GetProperty(status).GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
            if (id is "API-04" or "API-08" or "API-10") Assert.True(responses.GetProperty("201").GetProperty("headers").TryGetProperty("Location", out _));
            if (path.Name.Contains("{id}"))
            {
                var parameter = Assert.Single(op.Value.GetProperty("parameters").EnumerateArray(), x => x.GetProperty("name").GetString() == "id");
                Assert.Equal("path", parameter.GetProperty("in").GetString());
                Assert.True(parameter.GetProperty("required").GetBoolean());
                Assert.Equal("integer", parameter.GetProperty("schema").GetProperty("type").GetString());
            }
        }
        var queries = doc.GetProperty("paths").GetProperty("/api/v1/borrowings").GetProperty("get").GetProperty("parameters").EnumerateArray().ToDictionary(x => x.GetProperty("name").GetString()!);
        foreach (var (name, choices, fallback) in new[] { ("status",new[] { "All","Active","Returned" },"All"), ("sort",new[] { "borrowedDate","expectedReturnDate" },"borrowedDate"), ("direction",new[] { "asc","desc" },"asc") })
        {
            Assert.Equal(choices, queries[name].GetProperty("schema").GetProperty("enum").EnumerateArray().Select(x => x.GetString()));
            Assert.Equal(fallback, queries[name].GetProperty("schema").GetProperty("default").GetString());
        }
        output.WriteLine("CONTRACT " + JsonSerializer.Serialize(new { result = "request/response required and nullable fields, strict properties, batch distinct/minimum, query enums/defaults, 16 operation status sets, error schemas, path parameters and create Location headers match required contracts" }));
    }
}
