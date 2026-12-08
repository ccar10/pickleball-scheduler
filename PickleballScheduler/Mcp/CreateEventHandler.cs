using System.Globalization;
using PickleballScheduler.Services;

namespace PickleballScheduler.Mcp;

public record CreateEventRequest(
    string? Name,
    string? Date,
    IReadOnlyList<string>? Players,
    int? PlayerCount,
    IReadOnlyList<string>? Courts,
    int? CourtCount,
    int? Rounds,
    string? Owner,
    bool Replace = false);

public record CreateEventOutcome(
    bool IsError,
    string Message,
    int? EventId,
    bool AlreadyExisted,
    bool Replaced = false,
    string? Url = null,
    int Players = 0,
    int Courts = 0,
    int Rounds = 0)
{
    public static CreateEventOutcome Error(string message) => new(true, message, null, false);
}

/// <summary>
/// Input handling for the MCP create_event tool: validates, fills defaults,
/// resolves the owner, guards against duplicates, then creates the event.
/// Kept free of MCP SDK types so it can be unit-tested directly.
/// </summary>
public class CreateEventHandler
{
    public const int DefaultRounds = 5;
    public const int MaxPlayers = 64;
    public const int MaxCourts = 32;
    public const int MaxRounds = 30;

    private readonly EventCreationService _creation;
    private readonly UserService _users;
    private readonly EventService _events;

    public CreateEventHandler(EventCreationService creation, UserService users, EventService events)
    {
        _creation = creation;
        _users = users;
        _events = events;
    }

    public async Task<CreateEventOutcome> HandleAsync(CreateEventRequest request, string baseUrl)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name))
            return CreateEventOutcome.Error("Event name is required.");

        if (!TryParseDate(request.Date, out var date))
            return CreateEventOutcome.Error($"Couldn't read the date \"{request.Date}\"; use YYYY-MM-DD.");

        List<string> players;
        if (request.Players is { Count: > 0 })
            players = UniqueNames(PlayerNameFormatter.ShortenAll(
                request.Players.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).ToList()));
        else if (request.PlayerCount is int pc)
            players = Enumerable.Range(1, Math.Max(0, pc)).Select(i => $"Player {i}").ToList();
        else
            return CreateEventOutcome.Error("Give either a list of player names or a player count.");

        List<string> courts;
        if (request.Courts is { Count: > 0 })
            courts = request.Courts.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).ToList();
        else if (request.CourtCount is int cc)
            courts = Enumerable.Range(1, Math.Max(0, cc)).Select(i => $"Court {i}").ToList();
        else
            return CreateEventOutcome.Error("Give either a list of court names or a court count.");

        var rounds = request.Rounds ?? DefaultRounds;
        if (rounds < 1) return CreateEventOutcome.Error("Rounds must be at least 1.");
        if (players.Count > MaxPlayers) return CreateEventOutcome.Error($"At most {MaxPlayers} players.");
        if (courts.Count > MaxCourts) return CreateEventOutcome.Error($"At most {MaxCourts} courts.");
        if (rounds > MaxRounds) return CreateEventOutcome.Error($"At most {MaxRounds} rounds.");
        if (players.Count < 4)
            return CreateEventOutcome.Error($"Only {players.Count} players given; need at least 4.");
        if (courts.Count < 1) return CreateEventOutcome.Error("Need at least 1 court.");

        var owner = await _users.GetOrCreateAsync(
            string.IsNullOrWhiteSpace(request.Owner) ? UserService.GuestName : request.Owner);

        var root = baseUrl.TrimEnd('/');
        var existing = await _creation.FindDuplicateAsync(name, date, owner.Id);
        var replaced = false;
        if (existing != null && request.Replace)
        {
            await _events.DeleteAsync(existing.Id);
            existing = null;
            replaced = true;
        }
        if (existing != null)
            return new CreateEventOutcome(false,
                $"\"{existing.Name}\" on {existing.Date:yyyy-MM-dd} already exists for {owner.Name}. Schedule: {root}/event/{existing.Id}/schedule",
                existing.Id, true, false, $"{root}/event/{existing.Id}/schedule");

        var evt = await _creation.CreateWithScheduleAsync(name, date, players, courts, rounds, owner.Id);
        var url = $"{root}/event/{evt.Id}/schedule";
        return new CreateEventOutcome(false,
            $"Created \"{evt.Name}\" on {evt.Date:yyyy-MM-dd}: {players.Count} players, {courts.Count} courts, {rounds} rounds. Schedule: {url}",
            evt.Id, false, replaced, url, players.Count, courts.Count, rounds);
    }

    private static bool TryParseDate(string? text, out DateTime date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        // DateTimeOffset keeps the calendar date as written ("...T19:00-05:00" stays on its own
        // day); DateTime.TryParse would convert to server-local time and can shift the day.
        if (!DateTimeOffset.TryParse(text.Trim(), CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeUniversal, out var parsed))
            return false;
        date = parsed.Date;
        return true;
    }

    /// <summary>Second "John" becomes "John (2)", third "John (3)" (case-insensitive).</summary>
    private static List<string> UniqueNames(IEnumerable<string> names)
    {
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var n in names)
        {
            seen[n] = seen.TryGetValue(n, out var c) ? c + 1 : 1;
            result.Add(seen[n] == 1 ? n : $"{n} ({seen[n]})");
        }
        return result;
    }
}
