# Connector Short Names, Court Names, Bye Column Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Connector-created events use "First L." player names; the tool description steers the AI to CourtReserve court names and to the tool itself; the schedule page hides the Bye column and its checkbox when nobody sits out.

**Architecture:** A pure static `PlayerNameFormatter` is applied by `CreateEventHandler` before its existing duplicate-suffix step. `Event.HasAnyByes()` drives the schedule page; the page computes it from the loaded event on each render, so reloads (regenerate, championship) stay correct with no extra state.

**Tech Stack:** .NET 8 Blazor Server, xUnit.

**Spec:** `docs/superpowers/specs/2026-11-27-connector-names-courts-byes-design.md`

## Global Constraints

- Setup form names unchanged; formatting applies only in `CreateEventHandler`.
- Rules: "Chris Caruso" → "Chris C."; "Mary Ann Smith" → "Mary S."; single word or already short ("Chris C.") unchanged; collisions → extend last-name letters until unique ("Chris Ca.", "Chris Co."); identical full last names → existing " (2)" suffix.
- Bye rule: no round has any bye → column off and checkbox hidden; otherwise unchanged (checkbox shown, default on).
- Test command: `dotnet test PickleballScheduler.Tests`.

## Review Focus

1. **Extra whitespace / casing** ("  chris   caruso ") → "chris C." (first name kept as given, initial upper-cased). Test in Task 1.
2. **Suffixes and punctuation in last names** ("Bob Smith Jr.", "Ann O'Neil", "Li Wei-Chen") → "Bob S.", "Ann O.", "Li W.". Treat a trailing "Jr."/"Sr."/"II"/"III" as not the last name. Test in Task 1.
3. **Collision where one name is already short** (["Chris C.", "Chris Caruso"]) → "Chris C." and "Chris C. (2)". The given short name can't be extended, so fall back to the suffix. Test in Task 1.
4. **One last name is a prefix of the other** ("Chris Cole", "Chris Coleman") → "Chris Cole" (full last name, no period) and "Chris Colem.". Test in Task 1.
5. **Championship round added to a no-bye event** that introduces sit-outs → column and checkbox appear after reload. Covered because the check reads `evt.Rounds` each render. Manual check in Task 2.

---

### Task 1: PlayerNameFormatter + handler + tool description

**Files:**
- Create: `PickleballScheduler/Mcp/PlayerNameFormatter.cs`
- Modify: `PickleballScheduler/Mcp/CreateEventHandler.cs` (player list built from names: call the formatter before `UniqueNames`)
- Modify: `PickleballScheduler/Mcp/PickleballTools.cs` (descriptions)
- Test: `PickleballScheduler.Tests/Mcp/PlayerNameFormatterTests.cs`, add a case to `CreateEventHandlerTests.cs`

**Interfaces:**
- Produces: `public static List<string> PlayerNameFormatter.ShortenAll(IReadOnlyList<string> names)`, which keeps order and length. It produces short names with letter-extension for collisions. Exact duplicates are left for `UniqueNames` to suffix.

- [ ] **Step 1: Write failing tests** `PlayerNameFormatterTests` (theory over single names, then collision cases):
  - "Chris Caruso"→"Chris C."; "Mary Ann Smith"→"Mary S."; "Cher"→"Cher"; "Chris C."→"Chris C."; "  chris   caruso "→"chris C."; "Bob Smith Jr."→"Bob S."; "Ann O'Neil"→"Ann O."; "Li Wei-Chen"→"Li W."
  - `["Chris Caruso","Chris Cole"]` → `["Chris Ca.","Chris Co."]`
  - `["Chris Cole","Chris Coleman"]` → `["Chris Cole","Chris Colem."]` (a full last name gets no period)
  - `["Chris Caruso","Chris Caruso"]` → `["Chris C.","Chris C."]` (suffix is the handler's job)
  - `["Chris C.","Chris Caruso"]` → `["Chris C.","Chris C."]`
  - `["Ann Lee","Bo Lee"]` → `["Ann L.","Bo L."]` (different first names, no extension)
  - Handler test `Names_AreShortened`: players `["Chris Caruso","Chris Cole","Ann Lee","Ann Lee"]` → stored names `Chris Ca., Chris Co., Ann L., Ann L. (2)`. Update existing handler tests whose expected names have two words, if any (the current ones use single words).
- [ ] **Step 2: Run** `dotnet test PickleballScheduler.Tests --filter "PlayerNameFormatter|Names_AreShortened"`. Expected: FAIL (type missing).
- [ ] **Step 3: Implement.**
  - Split on whitespace. Drop a trailing token among Jr., Jr, Sr., Sr, II, III, IV (case-insensitive) when more than 2 tokens remain.
  - A single token, or a last token that is one letter plus an optional ".", is unchanged.
  - Otherwise use the first token + " " + the last name's first letter, upper-cased, + ".".
  - Collisions: group by (first token, case-insensitive) among names that were shortened and whose short forms collide while their last names differ. Extend each to the shortest prefix length that makes the group's prefixes distinct, capped at the full last name.
- [ ] **Step 4: Update descriptions in `PickleballTools`.**
  - Tool: "Creates a pickleball round robin / mixer / ladder-style schedule… Use this whenever the user asks to set up, create or schedule a round robin, mixer or pickleball event, even if they don't mention pb-maker."
  - `players`: "Full names as listed in CourtReserve; pb-maker shortens them to 'First L.' itself."
  - `courts`: "Court names exactly as CourtReserve lists them for this event. Always send these when known; use court_count only if names aren't available."
- [ ] **Step 5: Run** `dotnet test PickleballScheduler.Tests`. Expected: all pass.
- [ ] **Step 6: Commit** `feat(mcp): shorten player names to First L.; steer AI to court names and tool`

### Task 2: Bye column hidden when nobody sits out

**Files:**
- Modify: `PickleballScheduler/Models/Event.cs` (add `HasAnyByes()`)
- Modify: `PickleballScheduler/Components/Pages/Schedule.razor:28-30, 133, 173`
- Test: `PickleballScheduler.Tests/Models/EventTests.cs`

**Interfaces:**
- Produces: `public bool Event.HasAnyByes()`, true if any `Rounds[i].Byes` is non-empty.

- [ ] **Step 1: Write failing tests:** `HasAnyByes_FalseWhenNoRoundHasByes`, `HasAnyByes_TrueWhenOneRoundHasABye`, `HasAnyByes_FalseWithNoRounds`.
- [ ] **Step 2: Run them.** Expected: FAIL. **Step 3:** implement. **Step 4:** run. Expected: PASS.
- [ ] **Step 5: Page.** Wrap the checkbox label in `@if (evt?.HasAnyByes() == true)`. Both column conditions become `showByeColumn && evt.HasAnyByes()` (use a local or computed property).
- [ ] **Step 6: Manual check.** Run locally: create 8 players / 2 courts → no Bye column, no checkbox, and print preview the same. Create 10 players / 2 courts → checkbox shown and on, column shows byes.
- [ ] **Step 7: Run** the full suite, then **commit** `feat(schedule): hide Bye column and toggle when nobody sits out`
