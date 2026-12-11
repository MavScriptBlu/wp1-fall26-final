# Rubric Map

Where each rubric line lives in the repo.

## 1. CI/CD Pipeline (20 pts)

- [.github/workflows/deploy.yml](../.github/workflows/deploy.yml)
- Runs on every push to main and every PR into main
- Restore, build, then `dotnet test` (no `--no-build`, no skipped tests), with Azurite running so the integration tests run too
- Builds the container image on every run to prove the Dockerfile works
- Deploy only runs on main, and only after the test job passes (`needs: build-and-test`): OIDC login, push the image tagged with the commit, roll the container app, wait for the revision to be ready
- After deploy it smoke tests `/health` on the live URL

## 2. Azure Deployment (20 pts)

- Runs in my assigned `wp1-s06-api` Azure Container App on the WebProgramming1 subscription: https://wp1-s06-api.calmground-75ec35e9.eastus2.azurecontainerapps.io
- No credentials anywhere: storage is reached with the app's managed identity, settings come from the container app config ([deploy-app.py](../scripts/deploy-app.py), [Program.cs](../src/ShopFloorTelemetry.Api/Program.cs))
- If storage is down at startup the app still boots and `/health` reports Unhealthy instead of crashing ([StorageInitializer.cs](../src/ShopFloorTelemetry.Api/Services/StorageInitializer.cs))

## 3. Data Tier & Persistence (15 pts)

- Full CRUD on machines and readings ([MachineEndpoints.cs](../src/ShopFloorTelemetry.Api/Endpoints/MachineEndpoints.cs), [ReadingEndpoints.cs](../src/ShopFloorTelemetry.Api/Endpoints/ReadingEndpoints.cs))
- Live data tier is Azure Blob Storage ([BlobTelemetryRepository.cs](../src/ShopFloorTelemetry.Api/Data/BlobTelemetryRepository.cs)), with the Table version in the repo too
- Layout: one folder per machine (works like a partition), newest-first file names, so the latest reading is one file read ([architecture.md](architecture.md))
- Data lives in Azure Storage, so restarts and scale-to-zero don't lose anything
- Deleting a machine cleans up its readings

## 4. Azure Ecosystem Utilization (15 pts)

- Official `Azure.Storage.Blobs` and `Azure.Data.Tables` SDKs
- One shared `BlobServiceClient` (or `TableServiceClient`) registered as a singleton, repository and services are scoped
- Managed identity through `Azure.Identity` `DefaultAzureCredential` with the assigned user identity
- Container Apps + shared Container Registry + Log Analytics, deployed with OIDC
- Repository pattern behind `ITelemetryRepository`, so Blob and Table swap with one setting

## 5. Automated Testing (15 pts)

98 xUnit tests in [tests/ShopFloorTelemetry.Tests](../tests/ShopFloorTelemetry.Tests):

- **PayloadParserTests:** good packet, empty packet, every field's min and max plus just past them, NaN, bad ids, status parsing, clock skew
- **AlertEvaluatorTests:** right under, right on, and over every warning and critical line, Down status, worst gauge wins, custom thresholds
- **ReadingKeyBuilderTests:** newest-first sorting, uniqueness, round trip
- **SimulatedMachineTests:** down and idle machines read zero load, vibration and rpm, the spindle cools slow, and every fake packet passes the parser
- **TelemetryServiceTests:** saves good packets, drops bad and unknown ones, updates keep id and time, stale detection
- **EndpointTests:** real HTTP with `WebApplicationFactory` for health, ingest, machine CRUD, reading CRUD, dashboard
- **BlobRepositoryIntegrationTests / TableRepositoryIntegrationTests:** both real repositories against Azurite in CI

## 6. Application Logging (15 pts)

`ILogger<T>` everywhere it matters, all parameterized:

- **Information:** every ingested reading, machine created/updated/deleted, storage ready, simulator started
- **Warning:** threshold alerts, rejected packets, unknown machines, duplicate machines
- **Error:** storage failures with the exception passed in, simulator tick failures, startup storage failures
- Single-line console output so it reads clean in the Container Apps log stream (`az containerapp logs show`)
