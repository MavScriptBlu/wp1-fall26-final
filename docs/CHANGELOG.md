# Changelog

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
