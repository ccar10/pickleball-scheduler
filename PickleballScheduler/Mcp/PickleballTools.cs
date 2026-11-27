using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace PickleballScheduler.Mcp;

/// <summary>MCP tools exposed to AI assistants (e.g. Grok custom connectors).</summary>
[McpServerToolType]
public class PickleballTools
{
    // Parameter names are snake_case on purpose: they are the tool's public JSON schema.
    [McpServerTool(Name = "create_event", Title = "Create pickleball round-robin event", Destructive = false, Idempotent = true)]
    [Description(
        "Creates a pickleball round robin (mixer, social, rotating-partner doubles) in pb-maker with a balanced, printable " +
        "schedule and returns a link to it. Use this whenever the user asks to set up, create, make or schedule a round robin, " +
        "mixer or pickleball event or schedule, even if they don't mention pb-maker; don't write the schedule yourself. " +
        "Event details usually come from the club's CourtReserve schedule: send the players' full names and the court names " +
        "exactly as CourtReserve lists them. " +
        "Give either 'players' (names) or 'player_count', and either 'courts' (names) or 'court_count'. " +
        "If an event with the same name, date and owner already exists, its link is returned instead of creating a copy.")]
    public static async Task<CallToolResult> CreateEvent(
        CreateEventHandler handler,
        IHttpContextAccessor httpContextAccessor,
        IConfiguration config,
        [Description("Event name, e.g. \"Tuesday Night Mixer\".")] string name,
        [Description("Event date as YYYY-MM-DD.")] string date,
        [Description("Players' full names as listed in CourtReserve. pb-maker shortens them to 'First L.' itself, so don't abbreviate.")] string[]? players = null,
        [Description("Number of players, used only when names aren't known (names become Player 1..N).")] int? player_count = null,
        [Description("Court names exactly as CourtReserve lists them for this event, e.g. [\"Court 3\", \"Court 4\"]. Always send these when known.")] string[]? courts = null,
        [Description("Number of courts. Use only if court names truly aren't available (they become Court 1..N).")] int? court_count = null,
        [Description("Number of rounds. Defaults to 5.")] int? rounds = null,
        [Description("pb-maker profile name the event belongs to. Defaults to Guest.")] string? owner = null)
    {
        var request = new CreateEventRequest(name, date, players, player_count, courts, court_count, rounds, owner);
        var outcome = await handler.HandleAsync(request, BaseUrl(httpContextAccessor, config));
        return new CallToolResult
        {
            IsError = outcome.IsError,
            Content = [new TextContentBlock { Text = outcome.Message }],
        };
    }

    private static string BaseUrl(IHttpContextAccessor accessor, IConfiguration config)
    {
        var configured = config["Mcp:PublicBaseUrl"];
        if (!string.IsNullOrWhiteSpace(configured)) return configured;
        var req = accessor.HttpContext?.Request;
        return req == null ? "" : $"{req.Scheme}://{req.Host}";
    }
}
