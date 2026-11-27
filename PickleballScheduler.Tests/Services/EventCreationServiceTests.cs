using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PickleballScheduler.Data;
using PickleballScheduler.Models;
using PickleballScheduler.Services;

namespace PickleballScheduler.Tests.Services;

public class EventCreationServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<AppDbContext> _options;

    public EventCreationServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        using var db = new AppDbContext(_options);
        db.Database.EnsureCreated();
        db.Users.Add(new User { Id = 1, Name = "Paul" });
        db.Users.Add(new User { Id = 2, Name = "Other" });
        db.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    private EventCreationService NewService(AppDbContext ctx) => new(ctx, new ScheduleGenerator());

    private static List<string> Names(int n) => Enumerable.Range(1, n).Select(i => $"N{i}").ToList();

    [Fact]
    public async Task CreateWithSchedule_SavesEventPlayersAndRounds()
    {
        using var ctx = new AppDbContext(_options);
        var created = await NewService(ctx).CreateWithScheduleAsync(
            "Mixer", new DateTime(2026, 12, 2), Names(8), new[] { "A", "B" }, 5, 1);

        using var readCtx = new AppDbContext(_options);
        var evt = await new EventService(readCtx).GetByIdAsync(created.Id);
        Assert.NotNull(evt);
        Assert.Equal("Mixer", evt!.Name);
        Assert.Equal(new DateTime(2026, 12, 2), evt.Date);
        Assert.Equal(2, evt.NumberOfCourts);
        Assert.Equal("A;B", evt.CourtNames);
        Assert.Equal(8, evt.EventPlayers.Count);
        Assert.Equal(5, evt.Rounds.Count);
        Assert.Equal(1, evt.UserId);
    }

    [Fact]
    public async Task CreateWithSchedule_MatchesOldPageBehavior()
    {
        using var ctx = new AppDbContext(_options);
        var created = await NewService(ctx).CreateWithScheduleAsync(
            "Mixer", DateTime.Today, Names(9), new[] { "A", "B" }, 6, null);

        using var readCtx = new AppDbContext(_options);
        var evt = (await new EventService(readCtx).GetByIdAsync(created.Id))!;
        var players = evt.EventPlayers.Select(ep => ep.Player).OrderBy(p => p.Id).ToList();

        var expected = new ScheduleGenerator().Generate(
            EventCreationService.ShuffleByEvent(players, evt.Id), 2, 6);

        static string Key(IEnumerable<Round> rounds) => string.Join("|", rounds
            .OrderBy(r => r.RoundNumber)
            .Select(r => string.Join(",", r.Matches.OrderBy(m => m.CourtNumber).Select(m =>
                $"{m.CourtNumber}:{m.Team1Player1Id}-{m.Team1Player2Id}v{m.Team2Player1Id}-{m.Team2Player2Id}"))));

        Assert.Equal(Key(expected.Rounds), Key(evt.Rounds));
    }

    private sealed class ThrowingGenerator : ScheduleGenerator
    {
        public override ScheduleResult Generate(List<Player> players, int numberOfCourts, int numberOfRounds)
            => throw new InvalidOperationException("boom");
    }

    [Fact]
    public async Task CreateWithSchedule_GeneratorFails_LeavesNothingBehind()
    {
        using (var ctx = new AppDbContext(_options))
        {
            var svc = new EventCreationService(ctx, new ThrowingGenerator());
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.CreateWithScheduleAsync("Mixer", DateTime.Today, Names(8), new[] { "A" }, 5, 1));
        }

        using var q = new AppDbContext(_options);
        Assert.Empty(q.Events);
        Assert.Empty(q.Players);
        Assert.Empty(q.EventPlayers);
    }

    [Fact]
    public async Task FindDuplicate_MatchesCaseInsensitiveNameSameDateSameOwner()
    {
        var date = new DateTime(2026, 12, 2);
        using (var ctx = new AppDbContext(_options))
            await NewService(ctx).CreateWithScheduleAsync("Tuesday Mixer", date, Names(4), new[] { "A" }, 1, 1);

        using var q = new AppDbContext(_options);
        var svc = NewService(q);
        Assert.NotNull(await svc.FindDuplicateAsync(" tuesday mixer ", date, 1));
        Assert.Null(await svc.FindDuplicateAsync("Tuesday Mixer", date.AddDays(1), 1));
        Assert.Null(await svc.FindDuplicateAsync("Tuesday Mixer", date, 2));
        Assert.Null(await svc.FindDuplicateAsync("Tuesday Mixer", date, null));
    }
}
