using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace ToolTrace.UnitTests.Api;

/// <summary>
/// The JSON contract is strict: a number is a JSON number (never a quoted string) and an enum is its name (never its
/// numeric value). The OpenAPI document says exactly that, so generated clients get plain integers and string enums.
/// </summary>
public sealed class JsonContractTests(DevelopmentPipelineApp app) : IClassFixture<DevelopmentPipelineApp>
{
    [Fact]
    public async Task A_number_sent_as_a_string_is_a_400()
    {
        using StringContent content = new("""{"name":"x","quantity":"5"}""", Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await app.Client.PostAsync(new Uri("/test/body", UriKind.Relative), content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_number_sent_as_a_number_is_accepted()
    {
        using StringContent content = new("""{"name":"x","quantity":5}""", Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await app.Client.PostAsync(new Uri("/test/body", UriKind.Relative), content);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Integers_are_documented_as_plain_integers()
    {
        JsonElement quantity = (await GetSchemaAsync("CreateOrderRequest")).GetProperty("properties").GetProperty("quantity");

        Assert.Equal("integer", quantity.GetProperty("type").ValueKind == JsonValueKind.Array
            ? Assert.Single(quantity.GetProperty("type").EnumerateArray()).GetString()
            : quantity.GetProperty("type").GetString());
        Assert.False(quantity.TryGetProperty("pattern", out _), quantity.GetRawText());
    }

    [Theory]
    [InlineData("ToolStatus", "Available")]
    [InlineData("OrderPriority", "Normal")]
    public async Task Enums_are_documented_as_their_names(string schemaName, string member)
    {
        JsonElement schema = await GetSchemaAsync(schemaName);

        string[] values = [.. schema.GetProperty("enum").EnumerateArray().Select(value => value.ToString())];
        Assert.Contains(member, values);
        Assert.All(schema.GetProperty("enum").EnumerateArray(), value => Assert.Equal(JsonValueKind.String, value.ValueKind));
    }

    private async Task<JsonElement> GetSchemaAsync(string name)
    {
        using HttpResponseMessage response = await app.Client.GetAsync(new Uri("/swagger/v1/swagger.json", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement document = await response.Content.ReadFromJsonAsync<JsonElement>();
        return document.GetProperty("components").GetProperty("schemas").GetProperty(name);
    }
}
