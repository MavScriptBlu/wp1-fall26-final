# Architecture

## The big picture

```mermaid
flowchart LR
    Simulator[Mock simulator<br/>background service] --> Service
    Machine[Real machine or curl] -->|POST /api/readings| Endpoints
    Endpoints[Minimal API endpoints] --> Service[TelemetryService]
    Service --> Parser[PayloadParser]
    Service --> Alerts[AlertEvaluator]
    Service --> Repo[ITelemetryRepository]
    Repo --> Storage[(Azure Blob Storage<br/>or Table Storage)]
    Dashboard[Dashboard page] -->|polls /api/dashboard| Endpoints
    Logs[ILogger] --> LogStream[Azure Log Stream]
```

Every packet goes down the same line, whether it came from the simulator or a real POST:

1. **Parse.** `PayloadParser` checks every field against real world limits and collects every problem, not just the first one.
2. **Check the machine.** Unknown machine ids get dropped and logged as a Warning.
3. **Grade it.** `AlertEvaluator` compares temp, load and vibration to the warning and critical lines from settings. Worst gauge wins. A machine that reports Down is always Critical.
4. **Save it.** The repository writes it to storage (Blob in the class subscription, Table anywhere it has table access).
5. **Log it.** Information for normal ingest, Warning for alerts and bad packets, Error (with the exception) when storage fails.

## Folders

```
src/ShopFloorTelemetry.Api
  Models/      the shapes: payload, reading, machine, dashboard tile
  Options/     settings classes bound from appsettings / App Settings
  Services/    parser, alert evaluator, telemetry service, simulator, startup initializer
  Data/        repository interface, Blob and Table Storage repositories, table entities
  Endpoints/   machine, reading and dashboard routes
  Health/      Table Storage health check
  wwwroot/     the dashboard (html, css, js)
tests/ShopFloorTelemetry.Tests
  Fakes/       in-memory repository and frozen clock for tests
  *Tests.cs    unit, endpoint and Azurite integration tests
```

## Data design: Blob version (what runs in Azure)

The runtime identity in the class subscription only has blob access on one container, so the live app stores JSON files:

```
uploads/
  telemetry/machines/{machineId}.json
  telemetry/readings/{machineId}/{readingId}.json
```

- The machine id folder works like a partition: everything for one machine is under one prefix.
- `readingId` is the same newest-first key the Table version uses (below). Blob listings always come back sorted by name, so listing a machine's folder gives the newest reading first, and "latest reading" means reading one file.
- Creates use If-None-Match so a duplicate id can't overwrite anything. Updates use If-Match so they can't create a file that wasn't there.

## Data design: Table version (no joins)

### Machines table

| Column | Value |
| --- | --- |
| PartitionKey | `machine` (there's only a handful, so one partition keeps "list all" to a single partition read) |
| RowKey | machine id, like `haas-vf2-01` |
| DisplayName, MachineType, Location | text |

### Readings table

| Column | Value |
| --- | --- |
| PartitionKey | machine id. One partition per machine, so writes spread out and there's no hot partition |
| RowKey | inverted time + short guid, like `2516056374038038263-2921c50d` |
| SpindleTemperatureCelsius, SpindleLoadPercent, VibrationMillimetersPerSecond, SpindleSpeedRpm | numbers |
| Status, AlertLevel | text |
| AlertReasons | reasons joined with `|` |
| RecordedAtUtc | when the machine took the reading |

**Why the weird RowKey:** Table Storage always sorts RowKeys A to Z and you can't flip it. So the key is `max ticks - reading ticks`, padded to 19 digits. The newest reading ends up with the smallest key, which means "latest reading for this machine" is a single partition query that grabs the first row. No scan, no sort. The guid tail keeps two packets in the same tick from colliding.

Every query the app runs is either a point read (PartitionKey + RowKey) or a single partition query. No full table scans anywhere.

## Azure services

| Service | Why |
| --- | --- |
| Container Apps (Consumption, scale 0 to 1) | Runs the API and dashboard container, with a live log stream |
| Container Registry (class shared) | Holds every image, tagged by commit so any deploy can be rolled back |
| Storage account (Blob, Table version in the repo) | Cheap storage that fits time series readings |
| User-assigned managed identity | Signs the app in to storage and the registry with no secrets |
| Log Analytics | Keeps the container logs |
| GitHub Actions + OIDC | Build, test and deploy on every push to main, no stored password |

## Dependency injection

- `BlobServiceClient` / `TableServiceClient` is a **singleton** (only the one the settings pick gets registered). The SDK is built to be shared, and making a new one per request wastes connections.
- Repository, parser, alert evaluator and telemetry service are **scoped**.
- The simulator and the startup initializer are **hosted services** that make their own scope each time they run.
- `TimeProvider` is injected so tests can freeze the clock.
