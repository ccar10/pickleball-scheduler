using Microsoft.EntityFrameworkCore;
using PickleballScheduler.Api;
using PickleballScheduler.Components;
using PickleballScheduler.Data;
using PickleballScheduler.Mcp;
using PickleballScheduler.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var dbPath = builder.Configuration.GetConnectionString("DefaultConnection")!;
var dataDir = Path.GetDirectoryName(dbPath.Replace("Data Source=", ""));
if (!string.IsNullOrEmpty(dataDir))
{
    Directory.CreateDirectory(dataDir);
}

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(dbPath));

builder.Services.AddScoped<PlayerService>();
builder.Services.AddScoped<EventService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<ScheduleGenerator>();
builder.Services.AddScoped<EventCreationService>();
builder.Services.AddScoped<CreateEventHandler>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddMcpServer()
    .WithHttpTransport(o => o.Stateless = true)
    .WithTools<PickleballTools>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

// MCP endpoint lives at /mcp/{key}. Anything under /mcp without the configured key
// (or when no key is configured at all) gets a plain 404.
app.Use(async (context, next) =>
{
    var path = context.Request.Path;
    if (path.StartsWithSegments("/mcp", StringComparison.OrdinalIgnoreCase, out var rest))
    {
        var key = rest.Value?.Trim('/').Split('/')[0];
        if (!McpAccess.IsAuthorized(app.Configuration["Mcp:Key"], key))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
    }
    await next();
});

app.UseStaticFiles();
app.UseAntiforgery();

app.MapMcp("/mcp/{key}");
app.MapEventsApi();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    try
    {
        db.Database.Migrate();
    }
    catch
    {
        // Schema mismatch — recreate from scratch (data is ephemeral)
        db.Database.EnsureDeleted();
        db.Database.Migrate();
    }

    var guest = db.Users.FirstOrDefault(u => u.Name == UserService.GuestName);
    if (guest == null)
    {
        guest = new PickleballScheduler.Models.User { Name = UserService.GuestName };
        db.Users.Add(guest);
        db.SaveChanges();
    }

    var orphans = db.Events.Where(e => e.UserId == null).ToList();
    if (orphans.Count > 0)
    {
        foreach (var e in orphans) e.UserId = guest.Id;
        db.SaveChanges();
    }
}

app.Run();
