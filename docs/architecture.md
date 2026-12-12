# Architecture

## The big picture

```mermaid
flowchart LR
    FakeMachines[Fake machines<br/>cutting cycle] --> Agent[/mtconnect/current<br/>MTConnect XML/]
    Agent -->|polled every 10 s live, 5 s locally| Adapter[MTConnect adapter<br/>background service]
    Adapter --> Service
    Machine[Real machine or curl] -->|POST /api/readings| Endpoints
    Endpoints[Minimal API endpoints] --> Service[TelemetryService]
    Service --> Parser[PayloadParser]
    Service --> Alerts[AlertEvaluator]
    Service --> Repo[ITelemetryRepository]
    Repo --> Storage[(Azure Blob Storage<br/>or Table Storage)]
    Dashboard[Dashboard page] -->|checks /api/dashboard every 5 s| Endpoints
    Logs[ILogger] --> LogStream[Azure Log Stream]
```

## Where the data comes from

Real shops don't have machines POSTing JSON. A Haas control (or almost any modern control) runs an **MTConnect agent**, a little web server that answers `/current` with an XML snapshot of the machine. Monitoring software polls that and does the rest.

This app does it the same way, just with fake machines:

- `ShopFloorSimulator` keeps one `SimulatedMachine` per registered machine and moves each one forward by real elapsed seconds. Each part is a tool change (15 s, spindle off), an air cut (20 s, light load), roughing (110 s, heavy load) and finishing (35 s, high rpm, light load). Tool wear builds during roughing, so load and vibration creep up over 4 parts until the tool gets swapped. Machines occasionally go idle (waiting on material) or down (crash, which also gets them a fresh tool). Temperature heats and cools slowly toward a target instead of jumping.
- `/mtconnect/current` writes all of that as an MTConnect Streams document: Execution, PartCount (ALL and BAD), RotaryVelocity, Load, Temperature, a vibration sample, a cycle phase event and cutting time.
- `MTConnectAdapterService` polls the feed with a typed `HttpClient`, parses it (`MTConnectStreamParser`), works out this shift's counters (`ShiftCounterTracker`), maps each machine to a normal `ReadingPayload` and hands it to `TelemetryService`. From there it's identical to a POST.

Swapping in a real machine is just pointing `MTConnect__AgentUrl` at its agent.

**Two clocks, on purpose:** the adapter takes a new reading from every machine every 10 seconds on the live site (5 locally, set by `MTConnect__PollSeconds`). The dashboard page checks for new readings every 5 seconds. So live, a new reading shows up on every other check. The machines themselves move forward in real seconds no matter how often anyone looks.

## The ingest line

Every packet goes down the same line, whether it came from the adapter or a real POST:

1. **Parse.** `PayloadParser` checks every field against real world limits and collects every problem, not just the first one.
2. **Check the machine.** Unknown machine ids get dropped and logged as a Warning.
3. **Grade it.** `AlertEvaluator` compares temp, load and vibration to the warning and critical lines from settings. Worst gauge wins. A machine that reports Down is always Critical.
4. **Save it.** The repository writes it to storage (Blob in the class subscription, Table anywhere it has table access). `StorageRetryPolicy` retries blips (408, 429, 500, 502, 503, 504) up to 3 times, waiting 200, 400 then 800 ms plus 10 to 100 ms of random jitter so a bunch of writers don't all retry at the same instant.
5. **Log it.** Debug for start and timing detail, Information for normal ingest, Warning for alerts, bad packets, slow writes (over 500 ms) and retries, Error (with the exception) when storage fails. Every log line for a reading carries its TraceId and MachineId scope.

## OEE

OEE (overall equipment effectiveness) is the number shops judge a machine by: **Availability x Performance x Quality**.

- **Availability** = cutting seconds / planned seconds this shift
- **Performance** = (parts x ideal cycle seconds) / cutting seconds, capped at 100%
- **Quality** = good parts / total parts

The ideal cycle is 165 seconds (the cutting part of one fake cycle). Shifts change over at 6 AM, 2 PM and 10 PM Central, and the counters start over at each changeover. If the app starts mid-shift it counts from when it first saw the machine. OEE shows up after a machine finishes its first part. When a machine is down or idle, its card says "OEE this shift" and how long it's been stopped ("Down 14 min, availability dropping"). `StatusChangeTracker` remembers when each machine last switched status, from the readings coming in. It lives in memory, which is fine with one replica, and after a restart it counts from the first reading it sees.

## Folders

```
src/ShopFloorTelemetry.Api
  Models/      the shapes: payload, reading, machine, dashboard tile
  Options/     settings classes bound from appsettings / App Settings
  Services/    parser, alert evaluator, telemetry service, fake machines, OEE, shifts, retries, startup initializer
  MTConnect/   XML writer and parser, status and reading mappers, agent client, adapter service
  Data/        repository interface, Blob and Table Storage repositories, table entities
  Endpoints/   machine, reading and dashboard routes
  Health/      storage health check (works for Blob or Table)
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
| Phase | cycle phase while running (optional) |
| ShiftPartCount, ShiftScrapCount, ShiftCuttingSeconds, ShiftPlannedSeconds | this shift's counters for OEE (optional) |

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
- `ShopFloorSimulator`, `ShiftCalendar`, `ShiftCounterTracker`, `StatusChangeTracker` and `StorageRetryPolicy` are **singletons** since they hold state (or nothing) that has to live across requests.
- `MTConnectAgentClient` is a **typed HttpClient** from `AddHttpClient`, so connections get pooled instead of a new socket every poll.
- The adapter and the startup initializer are **hosted services** that make their own scope each time they run.
- `TimeProvider` is injected so tests can freeze the clock.
