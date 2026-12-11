# Shop Floor Telemetry Hub

My Web Programming 1 final project. It's a live telemetry hub for CNC machines on a shop floor (think Haas mills and lathes). Machines send a packet every few seconds with spindle temperature, spindle load, vibration, rpm and status. The app checks every packet, grades it green / yellow / red like a stack light, saves it to Azure Storage, and shows it all on a dashboard that updates itself.

I picked this because I came from machining. Watching spindle temp and vibration is literally what I used to do on third shift, so it made sense to build the thing I wish we had.

**Live:** https://wp1-s06-api.calmground-75ec35e9.eastus2.azurecontainerapps.io (health check at `/health`)

**Pathway:** Option 1, IoT & Hardware Telemetry Hub. Changes from the brief are in [docs/final-project-brief.md](docs/final-project-brief.md).

## What's in it

- **ASP.NET Core Minimal API** (.NET 10) in a container on **Azure Container Apps** (the class WebProgramming1 subscription)
- **Azure Storage** behind one repository interface, two versions of it:
  - **Blob Storage** (`Azure.Storage.Blobs`): what runs in the class subscription, every machine and reading is a JSON file
  - **Table Storage** (`Azure.Data.Tables`): same contract, used locally and anywhere the app has table access
- **Managed identity** for storage, no keys or connection strings in Azure
- **Full CRUD** on machines and readings
- **Live dashboard** at `/` that polls every 5 seconds, with half-donut gauges and alert colors
- **Mock data simulator** that runs in the background so the board always has something going on
- **xUnit tests** (97 of them): parser edges, alert boundaries, key sorting, endpoint tests, and real Blob and Table Storage tests against Azurite
- **Structured logging** with `ILogger<T>` at Information, Warning and Error, readable in the Container Apps log stream
- **GitHub Actions**: build, test, build the image, then push and deploy to Azure only if the tests pass (OIDC login, no stored password)
- **`/health`** endpoint that only says Healthy if storage actually answers

## Running it locally

Needs the .NET 10 SDK and Azurite (the local Azure Storage emulator). I run Azurite with Podman:

```powershell
podman run -d --name azurite -p 10000:10000 -p 10002:10002 mcr.microsoft.com/azure-storage/azurite azurite --blobHost 0.0.0.0 --queueHost 0.0.0.0 --tableHost 0.0.0.0 --skipApiVersionCheck --loose
```

(npm works too: `npm install -g azurite` then `azurite --skipApiVersionCheck --loose`. The GitHub Actions runner uses Docker for this step since that's what it ships with.)

Then start the app:

```powershell
dotnet run --project src/ShopFloorTelemetry.Api
```

Development settings already point at Azurite (`UseDevelopmentStorage=true`) and use the Table version. `Storage__Provider=Blob` flips it to the Blob version, same as Azure. Four starter machines get seeded on first run and the simulator starts sending packets.

## Run the tests

```powershell
dotnet test
```

The Azurite tests skip themselves unless `AZURITE_TABLES_CONNECTION` and `AZURITE_BLOBS_CONNECTION` are set. With Azurite running, this runs all of them:

```powershell
$env:AZURITE_TABLES_CONNECTION = "UseDevelopmentStorage=true"
$env:AZURITE_BLOBS_CONNECTION = "UseDevelopmentStorage=true"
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
- [Changelog](docs/CHANGELOG.md)

## Config

Nothing secret lives in this repo. In Azure the container app gets its settings from `scripts/deploy-app.py`, and the IDs it needs come from GitHub repo variables (not secrets, they're just names and endpoints).

| Setting | What it's for |
| --- | --- |
| `Storage__Provider` | `Blob` or `Table` |
| `BlobStorage__ServiceUri` / `BlobStorage__ContainerName` | Blob account and container (managed identity signs in) |
| `TableStorage__ServiceUri` or `TableStorage__ConnectionString` | Table version |
| `AZURE_CLIENT_ID` | Which user-assigned managed identity to sign in as |
| `AlertThresholds__SpindleTemperatureWarningCelsius` etc. | Optional, tune the alert lines without a redeploy |
| `Simulator__Enabled` | `false` to turn off the fake data |
| `Simulator__IntervalSeconds` | How often the fake machines send a packet |
