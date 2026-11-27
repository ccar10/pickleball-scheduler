using Microsoft.EntityFrameworkCore;
using PickleballScheduler.Data;
using PickleballScheduler.Models;

namespace PickleballScheduler.Services;

/// <summary>
/// Creates a new event with its players and a generated schedule.
/// Shared by the setup page and the MCP create_event tool. Does no validation;
/// callers validate input first.
/// </summary>
public class EventCreationService
{
    private readonly AppDbContext _db;
    private readonly ScheduleGenerator _generator;

    public EventCreationService(AppDbContext db, ScheduleGenerator generator)
    {
        _db = db;
        _generator = generator;
    }

    public async Task<Event> CreateWithScheduleAsync(
        string name, DateTime date, IReadOnlyList<string> playerNames,
        IReadOnlyList<string> courtNames, int rounds, int? userId)
    {
        // All-or-nothing: a failure part way through must not leave an event without a
        // schedule (a retry would then find it as a "duplicate" and return a broken link).
        await using var tx = await _db.Database.BeginTransactionAsync();
        var events = new EventService(_db);
        var evt = await events.CreateAsync(name, date, courtNames.Count, string.Join(";", courtNames), userId);

        var players = new PlayerService(_db);
        var dbPlayers = new List<Player>();
        foreach (var playerName in playerNames)
            dbPlayers.Add(await players.CreateAsync(playerName));

        await events.SetPlayersAsync(evt.Id, dbPlayers.Select(p => p.Id).ToList());

        var result = _generator.Generate(ShuffleByEvent(dbPlayers, evt.Id), courtNames.Count, rounds);
        await events.SaveScheduleAsync(evt.Id, result);
        await tx.CommitAsync();
        return evt;
    }

    public async Task<Event?> FindDuplicateAsync(string name, DateTime date, int? userId)
    {
        var trimmed = name.Trim().ToLowerInvariant();
        var candidates = await _db.Events.Where(e => e.UserId == userId).ToListAsync();
        return candidates.FirstOrDefault(e =>
            e.Date.Date == date.Date && e.Name.Trim().ToLowerInvariant() == trimmed);
    }

    /// <summary>
    /// Shuffles the player list deterministically by event id so each event gets a
    /// different Whist labeling (which player is ∞, partner sequence, etc.). The
    /// schedule still satisfies Whist invariants regardless of input order — only
    /// the visual sequencing changes. Re-generating the same event yields the same
    /// schedule because the seed is the event id.
    /// </summary>
    public static List<Player> ShuffleByEvent(List<Player> source, int seed)
    {
        var rng = new Random(seed);
        var arr = source.ToArray();
        for (int i = arr.Length - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (arr[i], arr[j]) = (arr[j], arr[i]);
        }
        return arr.ToList();
    }
}
