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

## Changes from the brief (documented like you asked)

1. **.NET 10 instead of .NET 8.** The sample workflow says 8.0, but .NET 8 support ended in November 2026 and our class projects this semester are already on .NET 10. So the project, tests and workflow all use .NET 10.
2. **Azurite in the pipeline.** On top of the unit tests, CI starts Azurite (Microsoft's local Table Storage emulator) so the real repository code gets tested against real Table Storage behavior, without touching the live account.
3. **Smoke test after deploy.** The workflow hits `/health` on the live site after it deploys and fails if it doesn't come back 200.
4. **Container Apps instead of App Service.** The WebProgramming1 subscription gives each student a fixed container app and doesn't allow new App Service apps, so the final deploys into my assigned `wp1-s06-api` container app using the same OIDC + container registry pipeline pattern from class.
5. **Blob Storage instead of Table Storage.** My runtime managed identity only has Storage Blob Data Contributor on my `uploads` container, no table access. So the live app uses a Blob version of the repository: every machine and reading is a JSON file, laid out so the newest reading for a machine lists first. The Table version is still in the repo behind the same `ITelemetryRepository` interface, and both versions have integration tests against Azurite. Swapping between them is one setting (`Storage__Provider`), which is the whole point of the repository pattern.
6. **MTConnect feed instead of machines posting JSON.** Real CNC controls don't POST JSON, they run an MTConnect agent that monitoring software polls. So the fake machines serve MTConnect Streams XML at `/mtconnect/current` and a background adapter polls it and feeds the normal ingest line. `POST /api/readings` still works exactly like the brief says. I also added OEE per machine per shift, since that's the number a shop actually runs on.
7. **No secrets at all.** The app signs in to storage with its managed identity (`AZURE_CLIENT_ID`), and GitHub signs in to Azure with OIDC. There's no connection string or password anywhere.

No auth, per the scope guardrail.
