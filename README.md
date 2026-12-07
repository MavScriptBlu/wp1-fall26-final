# Shop Floor Telemetry Hub

My Web Programming 1 final project. It's a live telemetry hub for CNC machines on a shop floor (think Haas mills and lathes). Machines send a packet every few seconds with spindle temperature, spindle load, vibration, rpm and status. The app checks every packet, grades it green / yellow / red like a stack light, saves it to Azure Table Storage, and shows it all on a dashboard that updates itself.

I picked this because I came from machining. Watching spindle temp and vibration is literally what I used to do on third shift, so it made sense to build the thing I wish we had.

**Pathway:** Option 1, IoT & Hardware Telemetry Hub. Changes from the brief are in [docs/final-project-brief.md](docs/final-project-brief.md).

## What's in it

- **ASP.NET Core Minimal API** (.NET 10) running on **Azure App Service** (Linux)
- **Azure Table Storage** through the official `Azure.Data.Tables` SDK, behind a repository interface
- **Full CRUD** on machines and readings
- **Live dashboard** at `/` that polls every 5 seconds, with half-donut gauges and alert colors
- **Mock data simulator** that runs in the background so the board always has something going on
- **xUnit tests** (87 of them): parser edges, alert boundaries, row key sorting, endpoint tests, and real Table Storage tests against Azurite
- **Structured logging** with `ILogger<T>` at Information, Warning and Error, readable in Azure Log Stream
- **GitHub Actions**: build, test, then deploy to Azure only if the tests pass
- **`/health`** endpoint that only says Healthy if storage actually answers

## Run it on your machine

You need the .NET 10 SDK and Azurite (the local Table Storage emulator).

```powershell
npm install -g azurite
azurite-table --skipApiVersionCheck --loose
```

Or run Azurite in a container with Podman instead of npm:

```powershell
podman run -d --name azurite -p 10002:10002 mcr.microsoft.com/azure-storage/azurite azurite-table --tableHost 0.0.0.0 --skipApiVersionCheck --loose
```

(GitHub Actions uses Docker for this step because that's what the runner has. Your machine doesn't need Docker.)

Then in another terminal:

```powershell
dotnet run --project src/ShopFloorTelemetry.Api
```

Open the URL it prints. Development settings point at Azurite already (`UseDevelopmentStorage=true`), so there's nothing else to set up. Four starter machines get seeded on first run and the simulator starts sending packets.

## Run the tests

```powershell
dotnet test
```

The Azurite tests skip themselves unless `AZURITE_TABLES_CONNECTION` is set. To run all of them with Azurite going:

```powershell
$env:AZURITE_TABLES_CONNECTION = "UseDevelopmentStorage=true"
dotnet test
```

## API at a glance

| Method | Route | What it does |
| --- | --- | --- |
| GET | `/health` | Healthy / Unhealthy based on storage |
| POST | `/api/readings` | Ingest one packet |
| GET | `/api/machines` | List machines |
| GET | `/api/machines/{machineId}` | One machine |
| POST | `/api/machines` | Register a machine |
| PUT | `/api/machines/{machineId}` | Edit a machine |
| DELETE | `/api/machines/{machineId}` | Delete a machine and its readings |
| GET | `/api/machines/{machineId}/readings?take=20` | Newest readings, newest first |
| GET | `/api/machines/{machineId}/readings/{readingId}` | One reading |
| PUT | `/api/machines/{machineId}/readings/{readingId}` | Fix a reading (alert gets re-graded) |
| DELETE | `/api/machines/{machineId}/readings/{readingId}` | Delete a reading |
| GET | `/api/dashboard` | One tile per machine with its latest reading |
| GET | `/api/thresholds` | The alert lines the dashboard colors with |

Sample calls are in [src/ShopFloorTelemetry.Api/ShopFloorTelemetry.Api.http](src/ShopFloorTelemetry.Api/ShopFloorTelemetry.Api.http).

## Docs

- [Project brief and changes](docs/final-project-brief.md)
- [Architecture and data design](docs/architecture.md)
- [Rubric map](docs/rubric-map.md)
- [Azure setup commands](docs/azure-setup.md)
- [Demo script](docs/demo-script.md)
- [Changelog](docs/CHANGELOG.md)

## Config

Nothing secret lives in this repo. In Azure everything comes from App Settings:

| App Setting | What it's for |
| --- | --- |
| `TableStorage__ConnectionString` | Storage connection string (or use `TableStorage__ServiceUri` with managed identity) |
| `AlertThresholds__SpindleTemperatureWarningCelsius` etc. | Optional, tune the alert lines without a redeploy |
| `Simulator__Enabled` | `false` to turn off the fake data |
| `Simulator__IntervalSeconds` | How often the fake machines send a packet |
