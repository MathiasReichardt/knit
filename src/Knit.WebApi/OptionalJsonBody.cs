using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Http;

namespace Knit.WebApi;

/// <summary>A JSON body a route accepts but doesn't require.</summary>
internal readonly record struct OptionalBody<T>(T? Body, IResult? Problem) where T : class;

internal static class OptionalJsonBody
{
    /// <summary>
    /// The body, or null when there is none. A chunked request carries no
    /// <c>Content-Length</c>, so the body is read before deciding it is empty.
    /// In a route lambda, type the result explicitly: the route generator can't
    /// see the JSON context's generated properties, so it can't infer it.
    /// </summary>
    public static async Task<OptionalBody<T>> ReadAsync<T>(
        HttpRequest req, JsonTypeInfo<T> type, CancellationToken ct) where T : class
    {
        if (req.ContentLength == 0) return new(null, null);
        using var buffer = new MemoryStream();
        await req.Body.CopyToAsync(buffer, ct);
        if (buffer.Length == 0) return new(null, null);
        buffer.Position = 0;
        try { return new(await JsonSerializer.DeserializeAsync(buffer, type, ct), null); }
        catch (JsonException ex) { return new(null, ApiProblem.Problem(400, "invalid_json", ex.Message)); }
    }
}
