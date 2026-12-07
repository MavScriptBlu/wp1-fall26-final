# Demo Script (about 5 minutes)

**Before you hit record:** open the live site a minute early. Free tier apps nap after 20 minutes with no traffic, and the simulator only runs while the app is awake.

## 1. The pitch (30 sec)

"This is my Shop Floor Telemetry Hub. It's Option 1, the IoT telemetry hub, but for CNC machines, since that's where I came from. Machines send spindle temp, load, vibration, rpm and status. The app checks every packet, grades it like a stack light, saves it to Azure Table Storage, and shows it live."

## 2. The live site (1 min)

- Show the dashboard on the `azurewebsites.net` URL. Point out the gauges moving and the summary counts.
- Wait for a card to go yellow or red. Read the reason under it out loud.
- Click a card to show its history panel.
- Open `/health` in a new tab: "Healthy only if Table Storage actually answers."

## 3. CRUD with the API (1 min)

Use the `.http` file or curl against the live URL:

- POST a new machine, it shows up on the dashboard
- POST a reading with spindle temp at 85, it comes back Critical
- POST a bad packet, show the 400 listing every problem
- PUT that reading back to a normal temp, alert re-grades to Normal
- DELETE the reading, then DELETE the machine

## 4. The code (1 min)

- `TableTelemetryRepository`: one partition per machine, newest-first RowKey, one shared `TableServiceClient`
- `AlertEvaluator`: on the line counts as over
- `appsettings.json` thresholds, and the App Settings in the portal showing the connection string is NOT in the repo

## 5. Tests and pipeline (1 min)

- Show the Actions tab: build, tests (87 passing, Azurite running in CI), deploy only after tests pass, then the `/health` smoke test
- Open a test file, show the boundary tests (69.99 Normal, 70 Warning, 85 Critical)

## 6. Logs (30 sec)

- Run `az webapp log tail --name shopfloor-telemetry-blu --resource-group wp1-final-rg`
- Point out an Information ingest line, a Warning threshold alert, and the bad packet Warning from step 3
