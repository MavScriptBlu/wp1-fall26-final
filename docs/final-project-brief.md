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
| Compute | ASP.NET Core Minimal API on App Service | Same. Linux App Service, Free F1 plan |
| Data tier | Azure Table Storage / Cosmos Table API | Azure Table Storage |
| Frontend | Auto-polling dashboard with gauges | Same. Static page served by the API, polls every 5 seconds |
| Testing | Payload parsers & alert boundaries | Same, plus endpoint tests and Azurite integration tests |
| Logging | Ingest metrics, packet anomalies | Same, with `ILogger<T>` |
| CI/CD | GitHub Actions to Azure | Same |

## Changes from the brief (documented like you asked)

1. **.NET 10 instead of .NET 8.** The sample workflow says 8.0, but .NET 8 support ended in November 2026 and our class projects this semester are already on .NET 10. So the project, tests and workflow all use .NET 10.
2. **Azurite in the pipeline.** On top of the unit tests, CI starts Azurite (Microsoft's local Table Storage emulator) so the real repository code gets tested against real Table Storage behavior, without touching the live account.
3. **Smoke test after deploy.** The workflow hits `/health` on the live site after it deploys and fails if it doesn't come back 200.
4. **Connection string in App Settings, managed identity ready.** The app reads `TableStorage__ConnectionString` from App Settings. It also supports `TableStorage__ServiceUri` with managed identity, so the secret can go away completely. Setup for both is in [azure-setup.md](azure-setup.md).

No auth, per the scope guardrail.
