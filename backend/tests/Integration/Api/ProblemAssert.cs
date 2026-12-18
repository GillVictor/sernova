using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ServNova.Integration.Tests.Api;

public static class ProblemAssert
{
    /// <summary>Checks the status and the stable code of a problem+json answer; returns the body.</summary>
    public static async Task<JsonElement> IsAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        ArgumentNullException.ThrowIfNull(response);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"Expected {(int)status} {code}, got {(int)response.StatusCode}: {body}");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var json = JsonDocument.Parse(body).RootElement;
        Assert.Equal(code, json.GetProperty("code").GetString());
        return json;
    }

    public static async Task HasFieldErrorAsync(HttpResponseMessage response, string field, string fieldCode)
    {
        var json = await IsAsync(response, HttpStatusCode.UnprocessableEntity, "VALIDATION_FAILED");
        var errors = json.GetProperty("errors").EnumerateArray().Select(e => (e.GetProperty("field").GetString(), e.GetProperty("code").GetString())).ToList();
        Assert.Contains((field, fieldCode), errors);
    }

    public static Task<T?> ReadAsync<T>(this HttpResponseMessage response) =>
        response.Content.ReadFromJsonAsync<T>(ApiHost.Json);
}
