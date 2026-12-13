# Shop Floor Telemetry Hub

My Web Programming 1 final project. It's a live telemetry hub for CNC machines on a shop floor (think Haas mills and lathes). Machines send a packet every few seconds with spindle temperature, spindle load, vibration, rpm and status. The app checks every packet, grades it green / yellow / red like a stack light, saves it to Azure Storage, and shows it all on a dashboard that updates itself. Each machine also gets a live OEE score (the uptime x speed x good parts number every shop runs on).

I picked this because I came from machining. Watching spindle temp and vibration is literally what I used to do on third shift, so it made sense to build the thing I wish we had.

**Live:** https://wp1-s06-api.calmground-75ec35e9.eastus2.azurecontainerapps.io (health check at `/health`)

**Pathway:** Option 1, IoT & Hardware Telemetry Hub. Every change from the original plan (data tier, hosting, data source and the rest) is laid out with the reason in [docs/final-project-brief.md](docs/final-project-brief.md#changes-from-the-brief).

## What's in it

- **ASP.NET Core Minimal API** (.NET 10) in a container on **Azure Container Apps** (the class WebProgramming1 subscription)
- **Azure Storage** behind one repository interface, two versions of it:
  - **Blob Storage** (`Azure.Storage.Blobs`): what runs in the class subscription, every machine and reading is a JSON file
  - **Table Storage** (`Azure.Data.Tables`): same contract, used locally and anywhere the app has table access
- **Managed identity** for storage, no keys or connection strings in Azure
- **Full CRUD** on machines and readings
- **Live dashboard** at `/` that checks for new readings every 5 seconds: a shift board up top, and a card per machine with a real stack light, half-donut gauges and yellow and black hazard tape when something needs a person now. Fonts are Atkinson Hyperlegible and Barlow Condensed, served from the app itself (both under the SIL Open Font License, licenses in `wwwroot/fonts`)
- **Fake machines that cut like real ones:** every part runs a tool change, air cut, roughing and finishing pass, with rpm, load and vibration moving together. The tool wears over 4 parts, so vibration and load creep up until a fresh tool goes in. Run time only counts while the spindle is turning, and every finished cycle counts a part (with the odd scrap)
- **How often things update:** two different clocks. Each machine gets a new reading every 10 seconds on the live site (every 5 seconds when I run it locally), since that's how often the adapter polls the MTConnect feed. The dashboard page checks for new readings every 5 seconds, so on the live site every other check shows the same numbers. That's on purpose: a 10 second reading keeps storage writes down in the class subscription
- **MTConnect, the way a real shop does it:** the fake machines serve their numbers at `/mtconnect/current` in MTConnect Streams XML (the format Haas and most modern controls speak), and a background adapter polls that feed and pushes each machine through the same ingest line as a POST. Pointing `MTConnect__AgentUrl` at a real agent is all it would take to watch real machines
- **OEE per machine** for the current shift (6 AM, 2 PM, 10 PM changeovers): availability, performance and quality on every dashboard card. A stopped machine shows how long it's been down or idle, since that's what drags its availability down
- **xUnit tests** (195 of them): parser edges, alert boundaries, key sorting, the cutting cycle, MTConnect parsing, OEE math, shift counters, retries, endpoint tests, and real Blob and Table Storage tests against Azurite
- **Structured logging** with `ILogger<T>` at Debug, Information, Warning and Error. Every reading gets a TraceId and MachineId scope, ingest timing is logged (Warning when a write runs slow), and production writes JSON logs so the Container Apps log stream can be filtered by field
- **Retries with jitter** on storage writes: blips like 429 and 503 get retried with doubling waits plus a little random wait, real errors fail right away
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

Development settings already point at Azurite (`UseDevelopmentStorage=true`) and use the Table version. `Storage__Provider=Blob` flips it to the Blob version, same as Azure. Four starter machines get seeded on first run, and the adapter starts polling the fake MTConnect feed every 5 seconds (it's 10 on the live site).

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

Every route below can be tried right in the browser at [`/swagger`](https://wp1-s06-api.calmground-75ec35e9.eastus2.azurecontainerapps.io/swagger). The dashboard itself only reads, so Swagger is where the adds, edits and deletes happen. The raw OpenAPI doc is at `/openapi/v1.json`.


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
| GET | `/swagger` | Try every route from the browser |
| GET | `/openapi/v1.json` | The OpenAPI doc Swagger reads |
| GET | `/mtconnect/current` | The fake machines as an MTConnect Streams document (404 when the simulator is off) |

Sample calls are in [src/ShopFloorTelemetry.Api/ShopFloorTelemetry.Api.http](src/ShopFloorTelemetry.Api/ShopFloorTelemetry.Api.http).

## Docs

- [Project brief and changes from the original plan](docs/final-project-brief.md)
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
| `Simulator__Enabled` | `false` to turn off the fake machines (and the `/mtconnect/current` feed) |
| `Simulator__BreakdownChancePerPart` / `Simulator__IdleChancePerPart` | How often a fake machine goes down or sits idle after a part |
| `MTConnect__AdapterEnabled` | `false` to stop the adapter from polling |
| `MTConnect__AgentUrl` | Agent to poll. Blank = this app's own fake feed |
| `MTConnect__PollSeconds` | How often each machine gets a new reading (10 on the live site, 5 locally) |
| `Oee__IdealCuttingSecondsPerPart` | The ideal cycle the performance number is measured against (165) |
| `Shifts__TimeZone` / `Shifts__StartHours` | When shifts change over, for the OEE counters |
