using PickleballScheduler.Mcp;

namespace PickleballScheduler.Api;

public record ApiCreateEventBody(
    string? Name,
    string? Date,
    string[]? Players,
    string[]? Courts,
    int? Rounds,
    string? Owner,
    bool? Replace);

/// <summary>
/// JSON endpoint for the Front Desk Console. Protected by the X-Api-Key header against
/// config Api:Key (separate from Mcp:Key); anything without a valid key gets a bare 404.
/// </summary>
public static class EventsApi
{
    public const string KeyHeader = "X-Api-Key";

    public static void MapEventsApi(this WebApplication app)
    {
        app.MapPost("/api/events", CreateAsync).DisableAntiforgery();
    }

    public static async Task<IResult> CreateAsync(
        HttpContext http, ApiCreateEventBody? body, CreateEventHandler handler, IConfiguration config)
    {
        if (!McpAccess.IsAuthorized(config["Api:Key"], http.Request.Headers[KeyHeader].FirstOrDefault()))
            return Results.NotFound();

        if (body == null)
            return Results.Json(new { message = "A JSON body is required." }, statusCode: StatusCodes.Status400BadRequest);

        var request = new CreateEventRequest(
            body.Name, body.Date, body.Players, null, body.Courts, null, body.Rounds, body.Owner, body.Replace ?? false);

        var outcome = await handler.HandleAsync(request, BaseUrl(http, config));
        if (outcome.IsError)
            return Results.Json(new { message = outcome.Message }, statusCode: StatusCodes.Status400BadRequest);

        return Results.Json(new
        {
            eventId = outcome.EventId,
            url = outcome.Url,
            players = outcome.Players,
            courts = outcome.Courts,
            rounds = outcome.Rounds,
            replaced = outcome.Replaced,
        });
    }

    private static string BaseUrl(HttpContext http, IConfiguration config)
    {
        var configured = config["Mcp:PublicBaseUrl"];
        if (!string.IsNullOrWhiteSpace(configured)) return configured;
        return $"{http.Request.Scheme}://{http.Request.Host}";
    }
}
