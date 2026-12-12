# Final Project Brief

**Student:** Darien "Blu" Johnas
**Class:** Web Programming 1, Fall 2026
**Project:** Shop Floor Telemetry Hub
**Repo:** https://github.com/MavScriptBlu/wp1-fall26-final

## Pathway

**Option 1: IoT & Hardware Telemetry Hub.** Pre-approved, so no proposal needed.

My twist on it is the subject: instead of drones or weather stations, it watches CNC machines on a shop floor. Each machine sends spindle temperature, spindle load, vibration, spindle speed and its run status. That's the stuff that tells you a tool is dull, a bearing is going, or somebody's feeding way too hard.

## Stack (same as the brief unless it says otherwise below)

| Piece | Brief | What I used |
| --- | --- | --- |
| Compute | ASP.NET Core Minimal API on App Service | Minimal API in a container on **Azure Container Apps** (my assigned `wp1-s06-api` app) |
| Data tier | Azure Table Storage / Cosmos Table API | **Azure Blob Storage** in my assigned `uploads` container. Table Storage version is still in the repo |
| Frontend | Auto-polling dashboard with gauges | Same. Static page served by the API, polls every 5 seconds |
| Testing | Payload parsers & alert boundaries | Same, plus endpoint tests and Azurite integration tests |
| Logging | Ingest metrics, packet anomalies | Same, with `ILogger<T>` |
| CI/CD | GitHub Actions to Azure | Same, with OIDC login and the class container registry |

## Changes from the brief

| # | Change | Before (the brief) | Now | Why |
| --- | --- | --- | --- | --- |
| 1 | .NET version | .NET 8 in the sample workflow | .NET 10 for the project, tests and workflow | .NET 8 support ended in November 2026 and our class projects this semester are already on .NET 10 |
| 2 | Compute | Azure App Service | Azure Container Apps, my assigned `wp1-s06-api` app | The WebProgramming1 subscription gives each student a fixed container app and doesn't allow new App Service apps. It deploys with the same OIDC + container registry pipeline pattern from class |
| 3 | Data tier | Azure Table Storage | Azure Blob Storage: every machine and reading is a JSON file, laid out so the newest reading for a machine lists first | My runtime managed identity only has Storage Blob Data Contributor on my `uploads` container, no table access. The Table version is still in the repo behind the same `ITelemetryRepository` interface, and swapping is one setting (`Storage__Provider`), which is the whole point of the repository pattern |
| 4 | Secrets | Connection string or publish profile | None. The app signs in to storage with its managed identity (`AZURE_CLIENT_ID`), and GitHub signs in to Azure with OIDC | There's no connection string or password anywhere |
| 5 | Data source | Machines posting JSON | Fake machines serve MTConnect Streams XML at `/mtconnect/current`, and a background adapter polls it and feeds the normal ingest line. `POST /api/readings` still works exactly like the brief says | Real CNC controls don't POST JSON, they run an MTConnect agent that monitoring software polls |
| 6 | Fake data | Random numbers | Each fake machine runs a real cutting cycle: tool change, air cut, roughing, finishing, with tool wear over 4 parts and slow heating and cooling | Random numbers made idle and down machines look wrong. Now the numbers act like a real spindle |
| 7 | OEE | Not in the brief | OEE per machine per shift (6 AM, 2 PM and 10 PM changeovers) on every card. Stopped machines show how long they've been down or idle | That's the number a shop actually runs on |
| 8 | Logging | Ingest metrics and packet anomalies | Those, plus TraceId and MachineId scopes on every reading, ingest timing, slow-write Warnings, retry Warnings and JSON logs in production | Lines up with our Week 11 milestone (4-tier logging, jittered retries) |
| 9 | Retries | Not in the brief | Storage writes retry blips (408, 429, 5xx) up to 3 times with doubling waits plus random jitter | Also Week 11. Real errors still fail right away |
| 10 | Testing | Unit tests | On top of the unit tests, CI starts Azurite (Microsoft's local Azure Storage emulator, Blob and Table) so the real repository code gets tested against real storage behavior | Tests the real storage code without touching the live account |
| 11 | Smoke test after deploy | Deploy and done | The workflow hits `/health` on the live site after it deploys and fails if it doesn't come back 200 | A green pipeline should mean the site is actually up |
| 12 | Look | Gauges | "Mill Finish" style: brushed aluminum, anodized blue shift board, a stack light on every card, hazard tape on alarms. Every text color passes WCAG AA, and the fonts are served by the app | Built to feel familiar to someone on the floor, and readable on a shop TV from a few feet back |

No auth, per the scope guardrail.
