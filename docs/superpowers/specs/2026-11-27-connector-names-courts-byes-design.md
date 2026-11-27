# Connector follow-ups: short names, CourtReserve courts, bye column — Design

**Date:** 2026-11-27
**Status:** Approved 2026-11-27
**Builds on:** `2026-11-24-grok-mcp-create-event-design.md`

## Intent

Client feedback after the Grok connector went live: printed schedules should
show players as "First L." the way the club refers to them, use the club's
real court names from CourtReserve, and not show an empty Bye column.

## Changes

### 1. Short player names (connector only)

`CreateEventHandler` formats each player name before creating the event.
The setup form is unchanged (names stay exactly as typed).

- "Chris Caruso" → "Chris C."
- Middle names: first word + last word's initial — "Mary Ann Smith" → "Mary S."
- Single word ("Cher") or already short ("Chris C.") → unchanged.
- Collisions after shortening: add letters of the last name until unique —
  "Chris Caruso", "Chris Cole" → "Chris Ca.", "Chris Co.". If the full last
  names are identical, fall back to the existing " (2)" suffix.
- Formatting happens before the existing duplicate-suffix step.

### 2. CourtReserve court names

No code change: the tool already accepts `courts`. The tool description is
reworded so Grok always passes the court names exactly as CourtReserve lists
them and uses `court_count` only when names aren't available.

### 3. Tool discoverability

Tool description also mentions "round robin", "mixer", "pickleball
schedule", so the AI picks the tool without the user naming pb-maker.

### 4. Bye column

On the schedule page, when no round has anyone sitting out:
the Bye column is off and the "Show Bye column" checkbox is hidden.
When any round has a bye, behavior is unchanged (checkbox shown, on).
Applies to all events, not just connector-created ones. (User: "hide and
be off when no one sits out".)

## Approaches considered

- **Format names in pb-maker (chosen):** consistent no matter what the AI
  sends.
- **Tell Grok to format names in the tool description:** no code, but AIs
  follow formatting instructions unreliably; collisions wouldn't be handled.

## Testing

- Unit tests for name formatting (every case above) and that the handler
  applies it.
- Unit test for the "anyone sits out?" check.
- Manual check of the schedule page: 8 players / 2 courts (no byes →
  no column, no checkbox) and 10 players / 2 courts (byes → as today).
- Description wording: no test; verified by asking Claude/Grok without
  saying "pb-maker".

## Left to the builder

Where the name formatter lives; exact description wording.
