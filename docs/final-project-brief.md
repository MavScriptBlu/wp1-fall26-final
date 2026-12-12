# Final Project Brief

**Student:** Darien "Blu" Johnas
**Class:** Web Programming 1, Fall 2026
**Project:** Shop Floor Telemetry Hub
**Repo:** https://github.com/MavScriptBlu/wp1-fall26-final
**Live:** https://wp1-s06-api.calmground-75ec35e9.eastus2.azurecontainerapps.io

## Pathway

**Option 1: IoT & Hardware Telemetry Hub.** Pre-approved, so no proposal needed.

My twist on it is the subject: instead of drones or weather stations, it watches CNC machines on a shop floor. Each machine sends spindle temperature, spindle load, vibration, spindle speed and its run status. That's the stuff that tells you a tool is dull, a bearing is going, or somebody's feeding way too hard.

## Stack: the brief vs what I built

| Piece | Brief | What I used |
| --- | --- | --- |
| Compute | ASP.NET Core Minimal API on App Service | Minimal API (.NET 10) in a container on **Azure Container Apps**, my assigned `wp1-s06-api` app |
| Data tier | Azure Table Storage / Cosmos Table API | **Azure Blob Storage** in my assigned `uploads` container. The Table Storage version is still in the repo behind the same interface |
| Data source | Devices posting telemetry | `POST /api/readings` still works, plus fake machines that serve **MTConnect** XML and an adapter that polls them |
| Frontend | Auto-polling dashboard with gauges | Same idea: static page served by the API, polls every 5 seconds, with gauges, stack lights and OEE per machine |
| Testing | Payload parsers & alert boundaries | Those, plus endpoint tests, the cutting cycle, MTConnect parsing, OEE math, shifts, retries, and Azurite integration tests (193 total) |
| Logging | Ingest metrics, packet anomalies | Those, with `ILogger<T>` scopes (TraceId, MachineId), timing, retries, and JSON logs in production |
| CI/CD | GitHub Actions to Azure | GitHub Actions with OIDC login, the class container registry, and a health check after every deploy |

## Changes from the original plan

| # | Change | Before (the brief) | Now | Why |
| --- | --- | --- | --- | --- |
| 1 | .NET version | .NET 8 in the sample workflow | .NET 10 everywhere | .NET 8 support ended November 2026, and our class projects this semester are already on 10 |
| 2 | Compute | Azure App Service | Azure Container Apps (`wp1-s06-api`) | The WebProgramming1 subscription gives each student one container app and doesn't allow new App Service apps |
| 3 | Data tier | Azure Table Storage | Azure Blob Storage, one JSON file per machine and per reading | My runtime identity only has Blob access on my `uploads` container. Table version still ships and switches with one setting (`Storage__Provider`) |
| 4 | Secrets | Connection string or publish profile | None. Managed identity for storage, OIDC for GitHub to Azure | The class setup is built for identities, and it means nothing secret lives in the repo |
| 5 | Data source | Machines posting JSON | Fake machines served as MTConnect Streams XML at `/mtconnect/current`, polled by a background adapter. `POST /api/readings` still works | Real CNC controls (Haas included) run an MTConnect agent that software polls. This is how a real shop would wire it |
| 6 | Fake data | Random numbers | Each fake machine runs a real cutting cycle: tool change, air cut, roughing, finishing, with tool wear over 4 parts and slow heating and cooling | Random numbers made idle and down machines look wrong. Now the numbers act like a real spindle |
| 7 | OEE | Not in the brief | OEE (availability x performance x quality) for the current shift on every card, with 6 AM, 2 PM and 10 PM changeovers. Stopped machines show how long they've been down or idle | OEE is the number shops actually run on, so the dashboard answers the question a supervisor would ask |
| 8 | Logging | Ingest metrics and packet anomalies | Those, plus TraceId and MachineId scopes on every reading, ingest timing, slow-write Warnings, retry Warnings and JSON logs in production | Lines up with our Week 11 milestone (4-tier logging, jittered retries) |
| 9 | Retries | Not in the brief | Storage writes retry blips (408, 429, 5xx) up to 3 times with doubling waits plus random jitter | Also Week 11. Real errors still fail right away |
| 10 | Testing | Unit tests | Unit tests plus endpoint tests and integration tests against Azurite (the local Azure Storage emulator, Blob and Table) running in CI | Tests the real storage code without touching the live account |
| 11 | Deploy check | Deploy and done | The pipeline hits `/health` on the live site after deploy and fails if it isn't 200 | A green pipeline should mean the site is actually up |
| 12 | Look | Gauges | "Mill Finish" style: brushed aluminum, anodized blue shift board, a stack light on every card, hazard tape on alarms. Every text color passes WCAG AA, fonts are served by the app | Built to feel familiar to someone on the floor, and readable on a shop TV from a few feet back |

No auth, per the scope guardrail.
