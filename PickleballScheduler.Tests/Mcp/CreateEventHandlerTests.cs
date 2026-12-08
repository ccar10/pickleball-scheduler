using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PickleballScheduler.Data;
using PickleballScheduler.Mcp;
using PickleballScheduler.Models;
using PickleballScheduler.Services;

namespace PickleballScheduler.Tests.Mcp;

public class CreateEventHandlerTests : IDisposable
{
    private const string Base = "https://pb.example";
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<AppDbContext> _options;

    public CreateEventHandlerTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        using var db = new AppDbContext(_options);
        db.Database.EnsureCreated();
        db.Users.Add(new User { Name = UserService.GuestName });
        db.Users.Add(new User { Name = "Paul" });
        db.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    private async Task<CreateEventOutcome> Handle(CreateEventRequest req, string baseUrl = Base)
    {
        using var ctx = new AppDbContext(_options);
        var handler = new CreateEventHandler(new EventCreationService(ctx, new ScheduleGenerator()), new UserService(ctx), new EventService(ctx));
        return await handler.HandleAsync(req, baseUrl);
    }

    private async Task<Event> Load(int id)
    {
        using var ctx = new AppDbContext(_options);
        return (await new EventService(ctx).GetByIdAsync(id))!;
    }

    private int EventCount()
    {
        using var ctx = new AppDbContext(_options);
        return ctx.Events.Count();
    }

    private static CreateEventRequest Req(
        string? name = "Mixer", string? date = "2026-12-02",
        IReadOnlyList<string>? players = null, int? playerCount = null,
        IReadOnlyList<string>? courts = null, int? courtCount = null,
        int? rounds = null, string? owner = null, bool replace = false)
        => new(name, date, players, playerCount, courts, courtCount, rounds, owner, replace);

    private static readonly string[] Six = { "Ann", "Bo", "Cy", "Di", "Ed", "Flo" };

    [Fact]
    public async Task Replace_DeletesOldAndCreatesNew()
    {
        var first = await Handle(Req(players: Six, courts: new[] { "A" }, owner: "Paul"));
        var second = await Handle(Req(players: Six, courts: new[] { "A" }, owner: "Paul", replace: true));

        Assert.False(second.IsError, second.Message);
        Assert.False(second.AlreadyExisted);
        Assert.True(second.Replaced);
        Assert.NotEqual(first.EventId, second.EventId);
        Assert.Equal($"{Base}/event/{second.EventId}/schedule", second.Url);
        Assert.Equal(6, second.Players);
        Assert.Equal(1, second.Courts);
        Assert.Equal(5, second.Rounds);
        using var ctx = new AppDbContext(_options);
        Assert.Null(await new EventService(ctx).GetByIdAsync(first.EventId!.Value));
        Assert.Equal(1, EventCount());
    }

    [Fact]
    public async Task Replace_WithNoExisting_CreatesAndIsNotReplaced()
    {
        var o = await Handle(Req(players: Six, courts: new[] { "A" }, replace: true));

        Assert.False(o.IsError, o.Message);
        Assert.False(o.Replaced);
        Assert.False(o.AlreadyExisted);
    }

    [Fact]
    public async Task NoReplace_ReturnsExisting()
    {
        var first = await Handle(Req(players: Six, courts: new[] { "A" }));
        var second = await Handle(Req(players: Six, courts: new[] { "A" }));

        Assert.True(second.AlreadyExisted);
        Assert.False(second.Replaced);
        Assert.Equal(first.EventId, second.EventId);
        Assert.Equal(1, EventCount());
    }

    [Fact]
    public async Task Names_CreateEvent_ReturnsLink()
    {
        var o = await Handle(Req(players: Six, courts: new[] { "Court 3", "Court 4" }), Base + "/");

        Assert.False(o.IsError, o.Message);
        Assert.NotNull(o.EventId);
        Assert.Equal(
            $"Created \"Mixer\" on 2026-12-02: 6 players, 2 courts, 5 rounds. Schedule: {Base}/event/{o.EventId}/schedule",
            o.Message);
        var evt = await Load(o.EventId!.Value);
        Assert.Equal(6, evt.EventPlayers.Count);
        Assert.Equal("Court 3;Court 4", evt.CourtNames);
        Assert.Equal(5, evt.Rounds.Count);
    }

    [Fact]
    public async Task Counts_GeneratePlaceholderNames()
    {
        var o = await Handle(Req(playerCount: 8, courtCount: 2));

        Assert.False(o.IsError, o.Message);
        var evt = await Load(o.EventId!.Value);
        Assert.Equal(
            Enumerable.Range(1, 8).Select(i => $"Player {i}"),
            evt.EventPlayers.Select(ep => ep.Player).OrderBy(p => p.Id).Select(p => p.Name));
        Assert.Equal("Court 1;Court 2", evt.CourtNames);
    }

    [Fact]
    public async Task NamesWinOverCounts()
    {
        var o = await Handle(Req(players: Six.Take(5).ToList(), playerCount: 12, courts: new[] { "A" }, courtCount: 3));

        Assert.False(o.IsError, o.Message);
        var evt = await Load(o.EventId!.Value);
        Assert.Equal(5, evt.EventPlayers.Count);
        Assert.Equal("A", evt.CourtNames);
    }

    [Fact]
    public async Task DuplicateNames_GetSuffix()
    {
        var o = await Handle(Req(players: new[] { "John", "Ann", "John", "Bo" }, courtCount: 1));

        Assert.False(o.IsError, o.Message);
        var evt = await Load(o.EventId!.Value);
        Assert.Equal(
            new[] { "John", "Ann", "John (2)", "Bo" },
            evt.EventPlayers.Select(ep => ep.Player).OrderBy(p => p.Id).Select(p => p.Name));
    }

    [Fact]
    public async Task Names_AreShortened()
    {
        var o = await Handle(Req(players: new[] { "Chris Caruso", "Chris Cole", "Ann Lee", "Ann Lee" }, courtCount: 1));

        Assert.False(o.IsError, o.Message);
        var evt = await Load(o.EventId!.Value);
        Assert.Equal(
            new[] { "Chris Ca.", "Chris Co.", "Ann L.", "Ann L. (2)" },
            evt.EventPlayers.Select(ep => ep.Player).OrderBy(p => p.Id).Select(p => p.Name));
    }

    [Fact]
    public async Task BlankNamesRemoved_ThenValidated()
    {
        var o = await Handle(Req(players: new[] { "A", "", "  ", "B", "C" }, courtCount: 1));

        Assert.True(o.IsError);
        Assert.Equal("Only 3 players given; need at least 4.", o.Message);
        Assert.Equal(0, EventCount());
    }

    public static IEnumerable<object[]> InvalidRequests() => new[]
    {
        new object[] { Req(name: "  ", playerCount: 8, courtCount: 2), "Event name is required." },
        new object[] { Req(courtCount: 2), "Give either a list of player names or a player count." },
        new object[] { Req(playerCount: 8), "Give either a list of court names or a court count." },
        new object[] { Req(playerCount: 8, courtCount: 2, rounds: 0), "Rounds must be at least 1." },
        new object[] { Req(playerCount: 65, courtCount: 2), "At most 64 players." },
        new object[] { Req(playerCount: 8, courtCount: 33), "At most 32 courts." },
        new object[] { Req(playerCount: 8, courtCount: 2, rounds: 31), "At most 30 rounds." },
        new object[] { Req(playerCount: 3, courtCount: 1), "Only 3 players given; need at least 4." },
        new object[] { Req(playerCount: 8, courtCount: 0), "Need at least 1 court." },
    };

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task InvalidInput_ReturnsErrorAndCreatesNothing(CreateEventRequest req, string expected)
    {
        var o = await Handle(req);

        Assert.True(o.IsError);
        Assert.Equal(expected, o.Message);
        Assert.Null(o.EventId);
        Assert.Equal(0, EventCount());
    }

    [Theory]
    [InlineData("2026-12-02")]
    [InlineData("2026-12-02T18:00:00")]
    [InlineData("December 2, 2026")]
    [InlineData("2026-12-02T00:30:00Z")]
    [InlineData("2026-12-02T21:00:00-08:00")]
    [InlineData("2026-12-02T19:00:00-05:00")]
    public async Task DateFormats_Parse(string date)
    {
        var o = await Handle(Req(date: date, playerCount: 4, courtCount: 1));

        Assert.False(o.IsError, o.Message);
        Assert.Equal(new DateTime(2026, 12, 2), (await Load(o.EventId!.Value)).Date);
    }

    [Fact]
    public async Task UnreadableDate_ReturnsError()
    {
        var o = await Handle(Req(date: "next tuesday", playerCount: 4, courtCount: 1));

        Assert.True(o.IsError);
        Assert.Equal("Couldn't read the date \"next tuesday\"; use YYYY-MM-DD.", o.Message);
    }

    [Fact]
    public async Task Owner_DefaultsToGuest()
    {
        var o = await Handle(Req(playerCount: 4, courtCount: 1));

        using var ctx = new AppDbContext(_options);
        var guest = ctx.Users.Single(u => u.Name == UserService.GuestName);
        Assert.Equal(guest.Id, (await Load(o.EventId!.Value)).UserId);
    }

    [Fact]
    public async Task Owner_MatchesExistingIgnoringCaseAndSpace()
    {
        var o = await Handle(Req(playerCount: 4, courtCount: 1, owner: "  paul "));

        using var ctx = new AppDbContext(_options);
        var paul = ctx.Users.Single(u => u.Name == "Paul");
        Assert.Equal(paul.Id, (await Load(o.EventId!.Value)).UserId);
        Assert.Equal(2, ctx.Users.Count());
    }

    [Fact]
    public async Task SameRequestTwice_ReturnsExisting()
    {
        var first = await Handle(Req(playerCount: 4, courtCount: 1, owner: "Paul"));
        var second = await Handle(Req(name: " mixer ", playerCount: 4, courtCount: 1, owner: "paul"));

        Assert.False(second.IsError);
        Assert.True(second.AlreadyExisted);
        Assert.Equal(first.EventId, second.EventId);
        Assert.Equal(
            $"\"Mixer\" on 2026-12-02 already exists for Paul. Schedule: {Base}/event/{first.EventId}/schedule",
            second.Message);
        Assert.Equal(1, EventCount());
    }
}
