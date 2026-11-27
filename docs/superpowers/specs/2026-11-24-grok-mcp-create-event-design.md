# Grok MCP Connector: Create Event — Design

**Date:** 2026-11-24
**Status:** Approved 2026-11-27

## Intent

The client already asks Grok (xAI) to set up round-robin events using
the schedule in CourtReserve, which Grok can read. The goal is to let Grok
create the pb-maker event itself through a custom MCP connector, so the
client gets back a link to a finished, printable schedule without retyping
anything into the form.

```
Client: "Set up Tuesday's 6pm round robin from CourtReserve"
Grok:   reads CourtReserve → name, date, players, courts
Grok:   calls pb-maker create_event(...)
Grok:   "Done — 14 players, 3 courts, 5 rounds: https://pb-maker.azurewebsites.net/event/123/schedule"
```

## Goals / non-goals / anti-goals

- **Goal:** one MCP tool, `create_event`, that Grok can call to produce a
  saved event with a generated schedule and return its link.
- **Non-goals (for now):** listing, editing, regenerating, swapping players,
  entering scores, championship round, event formats (Mixed / Fixed
  Partners). These may come later as additional tools.
- **Anti-goals:** a second deployment or new hosting cost; schedules that
  differ from what the form would produce for the same input; an open
  endpoint anyone on the internet can use to fill the database.

## Constraints

- Blazor Server, .NET 8, SQLite, Azure App Service free tier
  (pb-maker.azurewebsites.net). No AlwaysOn, so cold starts are possible;
  the existing keepalive workflow helps.
- Grok custom connectors need a public remote MCP server over Streamable
  HTTP. Grok's sign-in options for custom connectors aren't confirmed, so
  access control must not depend on OAuth.
- No real login in the app: "users" are name profiles (`UserService`).

## Approaches considered

- **A. MCP endpoint inside the existing app (chosen).** Official C# SDK
  (`ModelContextProtocol.AspNetCore`), one tool, shared service with the
  setup page. One deployment, no new cost, same code path as the form.
- **B. Separate MCP service calling a new REST API.** Two deployments, two
  keys, possibly a second Azure app. Too many parts for one tool.
- **C. REST API plus a third-party MCP bridge.** Outside dependency, likely
  eventual cost, another place for the key to leak.

The user picked A.

## Design

### Shared creation service

Move the creation steps from `EventSetup.razor` `GenerateSchedule()`
(create event → create players → set players → shuffle by event id →
`ScheduleGenerator.Generate` → `SaveScheduleAsync`) into a service method,
e.g. `EventCreationService.CreateWithScheduleAsync(...)`. The setup page
calls it for new events; the MCP tool calls it too. Behavior of the form
must not change. (The edit-existing-event path on the page may stay as it
is or share pieces; builder's call.)

### The `create_event` tool

Inputs:

| Input | Required | Notes |
|---|---|---|
| `name` | yes | Event name |
| `date` | yes | Date of the event (date only) |
| `players` | one of | List of player names, when CourtReserve has them |
| `player_count` | one of | Headcount only → names "Player 1" … "Player N" |
| `courts` | one of | List of court names (e.g. from CourtReserve) |
| `court_count` | one of | Number of courts → "Court 1" … "Court N" |
| `rounds` | no | Defaults to 5, same as the form |
| `owner` | no | Profile name; get-or-create via `UserService`; defaults to Guest |

- Exactly one of `players` / `player_count` and one of `courts` /
  `court_count`. If both are given, names win.
- Validation matches the form: at least 4 players, at least 1 court,
  rounds ≥ 1; blank names removed. Errors are plain sentences Grok can act
  on ("Only 3 players given; need at least 4.") and return as tool errors,
  not exceptions.
- The tool description tells Grok what each field is for and that
  CourtReserve is the usual source.

Output: a short text result with the event link
(`{base}/event/{id}/schedule`), plus players, courts and rounds counts, so
Grok can confirm to the client. The base URL comes from the incoming
request, with a config override if needed.

### Duplicate protection

If an event with the same name (case-insensitive), date and owner already
exists, don't create another. Return the existing event's link with a note
that it already existed. (Covers Grok retrying a call.)

### Access

- The MCP endpoint lives at a path containing a secret, e.g.
  `/mcp/{key}`; the key is an Azure app setting (never committed).
  Wrong or missing key → 404. If no key is configured, the endpoint is off.
- The client pastes the full URL into Grok → Connectors → New Connector →
  Custom.
- Exact wiring (route parameter on `MapMcp` vs. a small middleware check)
  is the builder's call based on what the SDK supports.
- Stateless HTTP transport preferred, so app restarts on the free tier
  don't break sessions.

### Testing

- Unit tests for the shared service and for the tool's input handling
  (validation, count-vs-names, defaults, duplicate detection).
- Manual check with the MCP Inspector against a local run.
- End-to-end: deploy, add the connector in Grok, create a real event from
  CourtReserve data, print it.

## Left to the builder

- Exact service/class names and where the tool class lives.
- Wiring of the secret-path check.
- Whether to also guard against obviously absurd inputs (e.g. 500 players)
  with a sensible cap.
- SDK package version compatible with .NET 8.
