# Rubric Map

Where each rubric line lives in the repo.

## 1. CI/CD Pipeline (20 pts)

- [.github/workflows/deploy.yml](../.github/workflows/deploy.yml)
- Runs on every push to main and every PR into main
- Restore, build, then `dotnet test` (no `--no-build`, no skipped tests), with Azurite running so the integration tests run too
- Publish and deploy only run on main, and only after the test job passes (`needs: build-and-test`)
- After deploy it smoke tests `/health` on the live URL

## 2. Azure Deployment (20 pts)

- Live on Azure App Service: `https://shopfloor-telemetry-blu.azurewebsites.net`
- Connection string comes from the `TableStorage__ConnectionString` App Setting, nothing hardcoded ([Program.cs](../src/ShopFloorTelemetry.Api/Program.cs))
- If storage is down at startup the app still boots and `/health` reports Unhealthy instead of crashing ([StorageInitializer.cs](../src/ShopFloorTelemetry.Api/Services/StorageInitializer.cs))
- Setup steps: [azure-setup.md](azure-setup.md)

## 3. Data Tier & Persistence (15 pts)

- Full CRUD on machines and readings ([MachineEndpoints.cs](../src/ShopFloorTelemetry.Api/Endpoints/MachineEndpoints.cs), [ReadingEndpoints.cs](../src/ShopFloorTelemetry.Api/Endpoints/ReadingEndpoints.cs))
- Partition design: one partition per machine, newest-first RowKeys, no full table scans ([architecture.md](architecture.md))
- Data lives in Azure Table Storage, so restarts don't lose anything
- Deleting a machine cleans up its readings in batches of 100

## 4. Azure Ecosystem Utilization (15 pts)

- Official `Azure.Data.Tables` SDK ([TableTelemetryRepository.cs](../src/ShopFloorTelemetry.Api/Data/TableTelemetryRepository.cs))
- One shared `TableServiceClient` registered as a singleton, repository and services are scoped
- Supports managed identity through `Azure.Identity` (`TableStorage__ServiceUri`)
- Repository pattern behind `ITelemetryRepository`

## 5. Automated Testing (15 pts)

87 xUnit tests in [tests/ShopFloorTelemetry.Tests](../tests/ShopFloorTelemetry.Tests):

- **PayloadParserTests:** good packet, empty packet, every field's min and max plus just past them, NaN, bad ids, status parsing, clock skew
- **AlertEvaluatorTests:** right under, right on, and over every warning and critical line, Down status, worst gauge wins, custom thresholds
- **ReadingKeyBuilderTests:** newest-first sorting, uniqueness, round trip
- **TelemetryServiceTests:** saves good packets, drops bad and unknown ones, updates keep id and time, stale detection
- **EndpointTests:** real HTTP with `WebApplicationFactory` for health, ingest, machine CRUD, reading CRUD, dashboard
- **TableRepositoryIntegrationTests:** the real repository against Azurite in CI

## 6. Application Logging (15 pts)

`ILogger<T>` everywhere it matters, all parameterized:

- **Information:** every ingested reading, machine created/updated/deleted, storage ready, simulator started
- **Warning:** threshold alerts, rejected packets, unknown machines, duplicate machines
- **Error:** storage failures with the exception passed in, simulator tick failures, startup storage failures
- Single-line console output so it reads clean in Azure Log Stream (`az webapp log tail`)
