# Grok MCP create_event Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let the client's Grok create a pb-maker event with a generated schedule through one MCP tool, `create_event`, and get back the schedule link.

**Architecture:** Event-creation steps move out of `EventSetup.razor` into `EventCreationService`, shared by the page and the MCP tool. A plain, SDK-free `CreateEventHandler` does input handling, validation, owner lookup and duplicate detection, so it's unit-testable. A thin MCP tool class wraps it. The MCP endpoint is mounted at `/mcp/{key}` in the existing app, with a middleware key check.

**Tech Stack:** .NET 8 Blazor Server, EF Core 8 + SQLite, xUnit, `ModelContextProtocol.AspNetCore` (official C# MCP SDK).

**Spec:** `docs/superpowers/specs/2026-11-24-grok-mcp-create-event-design.md`

## Global Constraints

- One deployment: the existing app `pb-maker.azurewebsites.net`; no new Azure resources.
- The form's behavior must not change. New events still shuffle players by event id before `ScheduleGenerator.Generate`.
- Validation matches the form: ≥ 4 players, ≥ 1 court, rounds ≥ 1, blank names removed.
- Rounds default: **5**. Owner default: **Guest** (`UserService.GuestName`).
- Generated names: `"Player 1"…"Player N"`, `"Court 1"…"Court N"`.
- Names win when both a list and a count are given.
- Duplicate = same name (case-insensitive, trimmed), same date (date part), same owner → return the existing link, don't create.
- Key comes from config `Mcp:Key` (Azure app setting `Mcp__Key`), never committed. Missing or empty config → endpoint off (404). Wrong key → 404.
- Link format: `{base}/event/{id}/schedule`. Base comes from config `Mcp:PublicBaseUrl` if set, else the request's scheme+host.
- Stateless HTTP transport.
- Caps (builder's call per spec, decided here): players ≤ 64, courts ≤ 32, rounds ≤ 30.

## Review Focus

1. **Date formats from Grok** ("2026-12-02", "2026-12-02T18:00:00", "December 2, 2026"): all parse to that date with no time part. Unparseable input gives a clear error. Test in Task 2.
2. **Duplicate player names from CourtReserve** (two "John"): both players are kept, and the second becomes "John (2)" so the printout can tell them apart. Test in Task 2.
3. **Owner name casing/whitespace** ("  paul " vs. existing "Paul"): matches the existing profile and doesn't create a new one. Test in Task 2.
4. **Inconsistent list + count** (5 names, `player_count` 12): names win, and the event has 5 players. Test in Task 2.
5. **Key edge cases:** no key configured, empty path key, and a key differing only in case are all rejected. Test in Task 3.

---

### Task 1: EventCreationService + page refactor

**Files:**
- Create: `PickleballScheduler/Services/EventCreationService.cs`
- Modify: `PickleballScheduler/Components/Pages/EventSetup.razor:298-338` (new-event path), `:347-357` (move `ShuffleByEvent`)
- Modify: `PickleballScheduler/Program.cs` (register `AddScoped<EventCreationService>()`)
- Test: `PickleballScheduler.Tests/Services/EventCreationServiceTests.cs`

**Interfaces:**
- Produces:
  - `EventCreationService(AppDbContext db, ScheduleGenerator generator)`
  - `Task<Event> CreateWithScheduleAsync(string name, DateTime date, IReadOnlyList<string> playerNames, IReadOnlyList<string> courtNames, int rounds, int? userId)`: creates the event (`NumberOfCourts = courtNames.Count`, `CourtNames = string.Join(";", courtNames)`), creates players, sets players, shuffles with `ShuffleByEvent(players, evt.Id)`, generates, saves. Returns the event. Does no validation; callers validate.
  - `Task<Event?> FindDuplicateAsync(string name, DateTime date, int? userId)`
  - `public static List<Player> ShuffleByEvent(List<Player> source, int seed)` (moved verbatim from the page)

Tests use the in-memory SQLite pattern from `EventServiceRegenerateTests` (open `SqliteConnection("DataSource=:memory:")`, `EnsureCreated`).

- [ ] **Step 1: Write failing tests**
  - `CreateWithSchedule_SavesEventPlayersAndRounds`: 8 names, courts `["A","B"]`, 5 rounds → reloaded via `EventService.GetByIdAsync`: `Name`, `Date`, `NumberOfCourts == 2`, `CourtNames == "A;B"`, `EventPlayers.Count == 8`, `Rounds.Count == 5`, `UserId` as passed.
  - `CreateWithSchedule_MatchesOldPageBehavior`: for the same event id and players, the saved matches equal `ScheduleGenerator.Generate(ShuffleByEvent(players, id), courts, rounds)` (compare player-id foursomes per round).
  - `FindDuplicate_MatchesCaseInsensitiveNameSameDateSameOwner`: existing "Tuesday Mixer" on 2026-12-02 owner 1 → found for `" tuesday mixer "`, same date, owner 1. Not found for a different date, a different owner, or `userId` null vs 1.
- [ ] **Step 2: Run** `dotnet test PickleballScheduler/PickleballScheduler.sln --filter EventCreationServiceTests`. Expected: FAIL (type not defined).
- [ ] **Step 3: Implement `EventCreationService`.** Move `ShuffleByEvent` from the page. Compare dates with `e.Date.Date == date.Date` (load candidates by owner, compare in memory if EF can't translate).
- [ ] **Step 4: Refactor `EventSetup.razor`.** The `isNew` branch calls `CreateWithScheduleAsync(eventName, eventDate, players.Select(p => p.Name).ToList(), courtNames, numberOfRounds, userId)`. The edit branch keeps its current code, calling `EventCreationService.ShuffleByEvent`. Register the service in `Program.cs`.
- [ ] **Step 5: Run** the full `dotnet test PickleballScheduler/PickleballScheduler.sln`. Expected: all pass.
- [ ] **Step 6: Manual check.** `dotnet run --project PickleballScheduler`, create an event in the browser, and confirm it opens the schedule as before.
- [ ] **Step 7: Commit** `refactor: extract EventCreationService from setup page`

### Task 2: CreateEventHandler (input handling, validation, owner, duplicates)

**Files:**
- Create: `PickleballScheduler/Mcp/CreateEventHandler.cs`
- Test: `PickleballScheduler.Tests/Mcp/CreateEventHandlerTests.cs`

**Interfaces:**
- Consumes: `EventCreationService` (Task 1), `UserService.GetOrCreateAsync(string)`, `UserService.GuestName`.
- Produces:
  - `public record CreateEventRequest(string? Name, string? Date, IReadOnlyList<string>? Players, int? PlayerCount, IReadOnlyList<string>? Courts, int? CourtCount, int? Rounds, string? Owner);`
  - `public record CreateEventOutcome(bool IsError, string Message, int? EventId, bool AlreadyExisted);`
  - `CreateEventHandler(EventCreationService creation, UserService users)`
  - `Task<CreateEventOutcome> HandleAsync(CreateEventRequest request, string baseUrl)`

Success message (exact shape): `Created "{name}" on {yyyy-MM-dd}: {P} players, {C} courts, {R} rounds. Schedule: {baseUrl}/event/{id}/schedule`
Duplicate message: `"{name}" on {yyyy-MM-dd} already exists for {owner}. Schedule: {baseUrl}/event/{id}/schedule`
`baseUrl` is trimmed of a trailing `/`.

- [ ] **Step 1: Write failing tests** (in-memory SQLite, real services):
  - `Names_CreateEvent_ReturnsLink`: 6 names, courts `["Court 3","Court 4"]`, date "2026-12-02" → `IsError == false`, message contains `/event/{EventId}/schedule`, event has 6 players, `CourtNames == "Court 3;Court 4"`, 5 rounds.
  - `Counts_GeneratePlaceholderNames`: `PlayerCount 8`, `CourtCount 2` → players "Player 1".."Player 8", courts "Court 1;Court 2".
  - `NamesWinOverCounts`: 5 names + `PlayerCount 12` → 5 players (Review Focus 4).
  - `DuplicateNames_GetSuffix`: `["John","Ann","John","Bo"]` → names `John, Ann, John (2), Bo` (Review Focus 2).
  - `BlankNamesRemoved_ThenValidated`: `["A","","  ","B","C"]` → error "Only 3 players given; need at least 4."
  - Errors (`IsError == true`, nothing created): missing name → "Event name is required."; neither players nor count → "Give either a list of player names or a player count."; neither courts nor count → "Give either a list of court names or a court count."; `Rounds 0` → "Rounds must be at least 1."; over the caps → "At most 64 players." / "At most 32 courts." / "At most 30 rounds."
  - `DateFormats_Parse` (theory): "2026-12-02", "2026-12-02T18:00:00", "December 2, 2026" → event `Date == new DateTime(2026,12,2)`. "next tuesday" → error "Couldn't read the date \"next tuesday\"; use YYYY-MM-DD." (Review Focus 1)
  - `Owner_DefaultsToGuest` and `Owner_MatchesExistingIgnoringCaseAndSpace`: existing "Paul", owner `"  paul "` → same user id, no new user row (Review Focus 3).
  - `SameRequestTwice_ReturnsExisting`: second call → `AlreadyExisted == true`, same `EventId`, one event in the DB.
- [ ] **Step 2: Run** `dotnet test ... --filter CreateEventHandlerTests`. Expected: FAIL.
- [ ] **Step 3: Implement `CreateEventHandler`.** Validation order matches the test list. Parse dates with `DateTime.TryParse(..., CultureInfo.InvariantCulture)` and take `.Date`. Owner: blank → look up the Guest user, else `GetOrCreateAsync(owner)`. Check for duplicates after owner resolution and before creation.
- [ ] **Step 4: Run** the full test suite. Expected: all pass.
- [ ] **Step 5: Commit** `feat(mcp): add create_event request handler`

### Task 3: MCP endpoint, key check, tool wrapper

**Files:**
- Modify: `PickleballScheduler/PickleballScheduler.csproj` (add `ModelContextProtocol.AspNetCore`, latest stable that builds on net8.0)
- Create: `PickleballScheduler/Mcp/McpAccess.cs`
- Create: `PickleballScheduler/Mcp/PickleballTools.cs`
- Modify: `PickleballScheduler/Program.cs`
- Modify: `PickleballScheduler/appsettings.json` (add `"Mcp": { "PublicBaseUrl": "https://pb-maker.azurewebsites.net" }`, no key)
- Modify: `PickleballScheduler/appsettings.Development.json` (add `"Mcp": { "Key": "dev-key", "PublicBaseUrl": "" }` for local testing only)
- Test: `PickleballScheduler.Tests/Mcp/McpAccessTests.cs`

**Interfaces:**
- Consumes: `CreateEventHandler`, `CreateEventRequest`, `CreateEventOutcome` (Task 2).
- Produces:
  - `public static bool McpAccess.IsAuthorized(string? configuredKey, string? providedKey)`: false if either is null/empty. Ordinal, case-sensitive, constant-time (`CryptographicOperations.FixedTimeEquals` over UTF-8 bytes).
  - Tool `create_event` with snake_case params `name, date, players, player_count, courts, court_count, rounds, owner`. Its description says CourtReserve is the usual source, dates are YYYY-MM-DD, and rounds default to 5.

- [ ] **Step 1: Write failing tests** `McpAccessTests`: (null,"x")→false, ("","")→false, ("k",null)→false, ("k","")→false, ("Key","key")→false, ("k","k")→true (Review Focus 5).
- [ ] **Step 2: Run them.** Expected: FAIL. **Step 3:** implement `McpAccess`. **Step 4:** run. Expected: PASS.
- [ ] **Step 5: Wire the SDK in `Program.cs`.** Register `CreateEventHandler` scoped; add `IHttpContextAccessor`. `AddMcpServer().WithHttpTransport(o => o.Stateless = true).WithTools<PickleballTools>()`. Before `UseAntiforgery`, add middleware: for paths under `/mcp`, take the second segment as the key; if `!McpAccess.IsAuthorized(config["Mcp:Key"], key)` → 404. Map with `app.MapMcp("/mcp/{key}")`. Exclude the MCP endpoint from antiforgery if needed.
- [ ] **Step 6: Implement `PickleballTools.CreateEvent`.** It builds a `CreateEventRequest`, computes the base URL (config `Mcp:PublicBaseUrl` if non-empty, else `{Request.Scheme}://{Request.Host}`), and calls `HandleAsync`. On `IsError`, return an MCP error result (`IsError = true`) with the message as text; otherwise return the message as text. Don't throw for validation errors.
- [ ] **Step 7: Build and test:** `dotnet build PickleballScheduler/PickleballScheduler.sln` and `dotnet test ...`. Expected: success, all pass.
- [ ] **Step 8: Local smoke test.** Run the app (Development) and run `npx @modelcontextprotocol/inspector`. Connect via Streamable HTTP to `http://localhost:<port>/mcp/dev-key`: `tools/list` shows `create_event`. Calling it with 8 names and 2 courts returns a link that opens a schedule in the browser. `/mcp/wrong` and `/mcp` → 404.
- [ ] **Step 9: Commit** `feat(mcp): expose create_event MCP tool behind secret URL`

### Task 4: Deploy and connect Grok (needs the user)

- [ ] **Step 1:** User generates a long random key (e.g. `[guid]::NewGuid().ToString("N")` twice, concatenated) and adds Azure app setting `Mcp__Key` on pb-maker. The key never goes in git or chat logs shared elsewhere.
- [ ] **Step 2:** With the user's go-ahead, merge `feature/grok-mcp` to master. The existing workflow builds, tests and deploys.
- [ ] **Step 3:** Smoke test the live site with the MCP Inspector against `https://pb-maker.azurewebsites.net/mcp/<key>`, and confirm the form still works.
- [ ] **Step 4:** Client adds the URL in Grok → Connectors → New Connector → Custom, then asks Grok to set up a real event from CourtReserve and prints it.
- [ ] **Step 5:** Update the project memory and the spec status.
