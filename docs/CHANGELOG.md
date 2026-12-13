# Changelog

## 1.5.0 - 2026-12-13

### Added
- Swagger page at `/swagger` so every route (adds, edits, deletes included) can be tried from the browser on the live site, since the dashboard only reads
- OpenAPI doc at `/openapi/v1.json` with a plain summary on every route
- "Try the API" link in the dashboard footer
- Tests that the OpenAPI doc lists every route and the Swagger page loads (195 tests total)

## 1.4.4 - 2026-12-12

### Changed
- Blank lines between members and blocks everywhere, so the code isn't crammed together
- Summaries on the rest of the public methods (both repositories, ParseResult, endpoints) and on the few properties whose names don't explain themselves
- Comments in appsettings.json, appsettings.Development.json, both .csproj files and the deploy script, which had next to none

## 1.4.3 - 2026-12-12

### Changed
- GitHub Actions bumped to versions that run on Node 24 (checkout v5, setup-dotnet v5, upload-artifact v6, azure/login v3), since GitHub dropped Node 20 from runners
- Summary comments on the public methods that were missing them, mostly the why behind the tricky parts (OEE math, MTConnect parsing, retries, storage writes)

## 1.4.2 - 2026-12-11

### Added
- Favicon: a little stack light (red, amber, green) on anodized blue with an aluminum base. SVG for modern browsers, PNG and ICO fallbacks, and an apple touch icon for phone home screens

## 1.4.1 - 2026-12-11

### Added
- Stopped machines label their OEE "OEE this shift" and say how long they've been down or idle ("Down 14 min, availability dropping"), so a high quality number next to a red lamp makes sense
- `statusSinceUtc` on each dashboard tile, from a new status change tracker (193 tests total)

### Changed
- Docs spell out the two update clocks: a new reading every 10 seconds live (5 locally), and the dashboard checking every 5 seconds

## 1.4.0 - 2026-12-11

### Changed
- New "Mill Finish" look: brushed aluminum background, anodized blue shift board, and cards that read like machine nameplates
- Each card has a stack light (red, amber, green) with only the current lamp lit. A red lamp pulses slow, and a card that needs someone now gets yellow and black hazard tape across the top
- Plain status words everywhere: Running clean, Needs a look, Check it now, Not reporting
- Shift board shows which shift is on and how much is left, from the same 6 AM, 2 PM and 10 PM changeovers the OEE uses
- Atkinson Hyperlegible for reading text and Barlow Condensed for machine names and numbers, both served from the app (no outside font downloads)
- Every text color still clears WCAG AA, keyboard focus is visible, there's a skip link, and motion turns off for anyone with reduced motion set

## 1.3.0 - 2026-12-11

### Added
- Fake machines run a real cutting cycle: tool change, air cut, roughing and finishing, with rpm, load and vibration stepping together. Tool wear makes roughing load and vibration creep up over 4 parts until a fresh tool goes in, and a worn tool roughs a little slower and makes more scrap
- Run time only counts spindle-on seconds, and every finished cycle counts a part
- Fake MTConnect agent at `/mtconnect/current` (MTConnect Streams 2.0 XML) and an adapter that polls it and runs each machine through the normal ingest line
- OEE for the current shift on every dashboard card, plus the cycle phase in the card footer and the history table
- Shift calendar (6 AM, 2 PM, 10 PM Central) and shift counters that reset at each changeover
- Jittered exponential retries on storage writes for 408, 429 and 5xx blips
- TraceId and MachineId log scopes on every reading, ingest timing in the logs, JSON console logs in production
- Tests for the cutting cycle, MTConnect parsing and mapping, OEE, shifts, retries and the new endpoint (186 tests total)

### Changed
- The old tick-based simulator is replaced by the MTConnect feed and adapter
- Each fake machine starts at a different point in the cycle so they don't all cut in lockstep

## 1.2.2 - 2026-12-11

### Fixed
- Idle machines read a flat 0 load, 0 vibration and 0 rpm, since the spindle isn't turning. Before they bounced around a little. Temp drifts down toward room temp

## 1.2.1 - 2026-12-11

### Fixed
- Fake machines that go down now actually stop: load, vibration and rpm drop to 0 and the spindle cools off slow. Before, a breakdown packet could still carry running numbers
- Down machines stay down a few ticks and come back idle instead of jumping right back to cutting
- Load and vibration dials go gray while a machine is down

### Added
- Simulator tests (97 tests total)

## 1.2.0 - 2026-12-11

### Changed
- Dashboard restyled: light, clean and high contrast. Every status color passes WCAG AA, status always shows as a word too, system fonts, no web font downloads, clear keyboard focus

## 1.1.0 - 2026-12-07

### Added
- Blob Storage version of the repository (`Storage__Provider=Blob`), since my class identity only has blob access
- Dockerfile and a Container Apps deploy (`scripts/deploy-app.py`) for my assigned `wp1-s06-api` app
- Blob integration tests against Azurite (92 tests total)

### Changed
- Pipeline deploys with OIDC + the class container registry instead of an App Service publish profile
- Health check works for either storage version

## 1.0.1 - 2026-12-07

### Added
- Podman command for running Azurite locally in the README

### Changed
- Pulled the Azure setup and demo notes out of the repo, they were prep notes, not project docs
- Cleaned up README and workflow wording

## 1.0.0 - 2026-12-07

First full version for the Web Programming 1 final.

### Added
- Minimal API on .NET 10 with full CRUD for machines and readings
- Azure Table Storage repository using `Azure.Data.Tables`, one shared `TableServiceClient`
- Readings partitioned by machine with newest-first row keys
- Payload parser that checks every field and reports every problem at once
- Alert evaluator with warning and critical lines for spindle temp, load and vibration (on the line counts as over)
- Background simulator for four CNC machines, with random spikes and breakdowns
- Startup initializer that makes the tables and seeds the starter machines
- `/health` endpoint backed by a real storage ping
- Live dashboard with gauges, alert colors, floor summary and a history panel
- 87 xUnit tests, including Azurite integration tests for the real repository
- GitHub Actions workflow: build, test, publish, deploy, then smoke test `/health`
- Docs: brief and changes, architecture, rubric map, Azure setup, demo script
