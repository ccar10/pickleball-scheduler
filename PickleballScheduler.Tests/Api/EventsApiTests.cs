using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PickleballScheduler.Api;
using PickleballScheduler.Data;
using PickleballScheduler.Mcp;
using PickleballScheduler.Models;
using PickleballScheduler.Services;

namespace PickleballScheduler.Tests.Api;

// Ruling: the test project has no Microsoft.AspNetCore.Mvc.Testing reference and adding a
// package needs approval, so these tests drive the endpoint delegate directly with a
// DefaultHttpContext and execute the returned IResult, instead of hosting via WebApplicationFactory.
public class EventsApiTests : IDisposable
{
    private const string Key = "secret-key";
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<AppDbContext> _options;

    public EventsApiTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        using var db = new AppDbContext(_options);
        db.Database.EnsureCreated();
        db.Users.Add(new User { Name = UserService.GuestName });
        db.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    private static ApiCreateEventBody Body(string[]? players = null) =>
        new("Social Play 10:30 AM", "2026-12-08", players ?? new[] { "Ann Lee", "Bo Ray", "Cy Fox", "Di Moe" },
            new[] { "Concord", "Court 3" }, null, "Middleton Front Desk", true);

    private async Task<(int Status, JsonElement? Json)> Call(
        string? configuredKey, string? providedKey, ApiCreateEventBody? body, string? publicBase = null)
    {
        var settings = new Dictionary<string, string?> { ["Api:Key"] = configuredKey, ["Mcp:PublicBaseUrl"] = publicBase };
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(),
        };
        http.Request.Scheme = "https";
        http.Request.Host = new HostString("pb.example");
        if (providedKey != null) http.Request.Headers["X-Api-Key"] = providedKey;
        http.Response.Body = new MemoryStream();

        using var ctx = new AppDbContext(_options);
        var handler = new CreateEventHandler(new EventCreationService(ctx, new ScheduleGenerator()), new UserService(ctx), new EventService(ctx));
        var result = await EventsApi.CreateAsync(http, body, handler, config);
        await result.ExecuteAsync(http);

        http.Response.Body.Position = 0;
        using var reader = new StreamReader(http.Response.Body);
        var text = await reader.ReadToEndAsync();
        JsonElement? json = text.Length == 0 ? null : JsonDocument.Parse(text).RootElement.Clone();
        return (http.Response.StatusCode, json);
    }

    [Theory]
    [InlineData("wrong")]
    [InlineData(null)]
    public async Task Api_WrongOrMissingKey_404(string? provided)
    {
        var (status, _) = await Call(Key, provided, Body());
        Assert.Equal(404, status);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public async Task Api_EmptyConfiguredKey_404(string? configured)
    {
        var (status, _) = await Call(configured, "", Body());
        Assert.Equal(404, status);
        (status, _) = await Call(configured, "anything", Body());
        Assert.Equal(404, status);
    }

    [Fact]
    public async Task Api_Valid_ReturnsJsonWithUrl()
    {
        var (status, json) = await Call(Key, Key, Body());

        Assert.Equal(200, status);
        var j = json!.Value;
        var id = j.GetProperty("eventId").GetInt32();
        Assert.EndsWith($"/event/{id}/schedule", j.GetProperty("url").GetString());
        Assert.StartsWith("https://pb.example/", j.GetProperty("url").GetString());
        Assert.Equal(4, j.GetProperty("players").GetInt32());
        Assert.Equal(2, j.GetProperty("courts").GetInt32());
        Assert.Equal(5, j.GetProperty("rounds").GetInt32());
        Assert.False(j.GetProperty("replaced").GetBoolean());
    }

    [Fact]
    public async Task Api_PublicBaseUrl_UsedForLink()
    {
        var (_, json) = await Call(Key, Key, Body(), "https://public.example/");
        Assert.StartsWith("https://public.example/event/", json!.Value.GetProperty("url").GetString());
    }

    [Fact]
    public async Task Api_SecondCallWithReplace_ReportsReplaced()
    {
        var (_, first) = await Call(Key, Key, Body());
        var (status, second) = await Call(Key, Key, Body());

        Assert.Equal(200, status);
        Assert.True(second!.Value.GetProperty("replaced").GetBoolean());
        Assert.NotEqual(first!.Value.GetProperty("eventId").GetInt32(), second.Value.GetProperty("eventId").GetInt32());
    }

    [Fact]
    public async Task Api_TooFewPlayers_400WithMessage()
    {
        var (status, json) = await Call(Key, Key, Body(new[] { "Ann Lee", "Bo Ray", "Cy Fox" }));

        Assert.Equal(400, status);
        Assert.Equal("Only 3 players given; need at least 4.", json!.Value.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Api_MissingBody_400()
    {
        var (status, json) = await Call(Key, Key, null);
        Assert.Equal(400, status);
        Assert.False(string.IsNullOrEmpty(json!.Value.GetProperty("message").GetString()));
    }
}
