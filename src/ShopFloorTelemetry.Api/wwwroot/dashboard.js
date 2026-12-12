/* ==========================================================
   SHOP FLOOR DASHBOARD
   Polls the API every few seconds and redraws the machine cards
   ========================================================== */

const pollIntervalMilliseconds = 5000;
const historyTake = 15;

// gauge max values just decide how full the half donut looks, they are not alert lines
const gaugeMaximums = { temperature: 120, load: 140, vibration: 12 };

let thresholds = null;
let selectedMachineId = null;

/* -------------------- helpers -------------------- */

// anything a person typed (machine names etc) goes through this before hitting innerHTML
function escapeHtml(text) {
  const holder = document.createElement("div");
  holder.textContent = text ?? "";
  return holder.innerHTML;
}

// "AirCut" -> "Air cut", so phases read like plain words on the card
function phaseLabel(phase) {
  if (!phase || phase === "None") return null;
  const spaced = phase.replace(/([a-z])([A-Z])/g, "$1 $2").toLowerCase();
  return spaced.charAt(0).toUpperCase() + spaced.slice(1);
}

function percent(value) {
  return Math.round(value * 100) + "%";
}

// OEE line: the big number first, then the three parts it's made of
function buildOee(tile) {
  const reading = tile.latestReading;
  if (!reading || reading.shiftPartCount === null || reading.shiftPartCount === undefined) return "";

  const partsText = `${reading.shiftPartCount} parts, ${reading.shiftScrapCount} scrap this shift`;
  if (!tile.oee) {
    return `<div class="card-oee"><span class="oee-label">OEE</span> waiting on first part &middot; ${partsText}</div>`;
  }

  const oee = tile.oee;
  return `
    <div class="card-oee">
      <span class="oee-label">OEE</span> <strong>${percent(oee.overall)}</strong>
      <span class="oee-parts">Availability ${percent(oee.availability)} &middot; Performance ${percent(oee.performance)} &middot; Quality ${percent(oee.quality)}</span>
      <span class="oee-parts">${partsText}</span>
    </div>`;
}

function levelName(level) {
  return (level ?? "Normal").toString().toLowerCase();
}

// same rule as the server: landing ON the line counts as crossing it
function gaugeColor(value, warningLine, criticalLine) {
  if (value >= criticalLine) return "var(--status-critical)";
  if (value >= warningLine) return "var(--status-warning)";
  return "var(--status-normal)";
}

function formatTime(isoText) {
  const recordedAt = new Date(isoText);
  return recordedAt.toLocaleTimeString([], { hour: "2-digit", minute: "2-digit", second: "2-digit" });
}

function setLive(isOnline, message) {
  const liveDot = document.getElementById("live-dot");
  liveDot.className = "live-dot " + (isOnline ? "online" : "offline");
  document.getElementById("live-text").textContent = message;
}

/* -------------------- gauges and cards -------------------- */

function buildGauge(label, value, unit, maximum, warningLine, criticalLine, isStopped = false) {
  const fill = Math.max(0, Math.min(1, value / maximum));
  // a stopped spindle has nothing to grade, so its load and vibration dials go gray
  const color = isStopped ? "var(--status-stale)" : gaugeColor(value, warningLine, criticalLine);
  return `
    <div class="gauge">
      <div class="gauge-dial" style="--fill:${fill.toFixed(3)};--color:${color}" role="img"
           aria-label="${escapeHtml(label)} ${value} ${escapeHtml(unit)}"></div>
      <span class="gauge-value">${value}${escapeHtml(unit)}</span>
      <span class="gauge-label">${escapeHtml(label)}</span>
    </div>`;
}

function buildCard(tile) {
  const machine = tile.machine;
  const reading = tile.latestReading;
  const level = reading ? levelName(reading.alertLevel) : "normal";

  let pillClass = level;
  let pillText = reading ? reading.alertLevel : "No data";
  if (tile.isStale) {
    pillClass = "stale";
    pillText = "No recent data";
  }

  let gaugesHtml = `<p class="muted">Waiting on the first packet...</p>`;
  let footerHtml = "";
  let reasonsHtml = "";

  if (reading) {
    const isStopped = reading.status === "Down";
    gaugesHtml = `<div class="gauges">
      ${buildGauge("Spindle temp", reading.spindleTemperatureCelsius, " C", gaugeMaximums.temperature,
        thresholds.spindleTemperatureWarningCelsius, thresholds.spindleTemperatureCriticalCelsius)}
      ${buildGauge("Spindle load", reading.spindleLoadPercent, "%", gaugeMaximums.load,
        thresholds.spindleLoadWarningPercent, thresholds.spindleLoadCriticalPercent, isStopped)}
      ${buildGauge("Vibration", reading.vibrationMillimetersPerSecond, " mm/s", gaugeMaximums.vibration,
        thresholds.vibrationWarningMillimetersPerSecond, thresholds.vibrationCriticalMillimetersPerSecond, isStopped)}
    </div>`;

    const phase = phaseLabel(reading.phase);
    const statusText = phase ? `${reading.status}, ${phase}` : reading.status;
    footerHtml = `<div class="card-footer">
      <span>${escapeHtml(statusText)} &middot; ${reading.spindleSpeedRpm.toLocaleString()} rpm</span>
      <span>${formatTime(reading.recordedAtUtc)}</span>
    </div>`;

    if (reading.alertReasons && reading.alertReasons.length > 0) {
      reasonsHtml = `<ul class="reasons">${reading.alertReasons.map(reason => `<li>${escapeHtml(reason)}</li>`).join("")}</ul>`;
    }
  }

  const cardClasses = ["machine-card", "level-" + level];
  if (tile.isStale) cardClasses.push("is-stale");
  if (machine.machineId === selectedMachineId) cardClasses.push("selected");

  return `
    <article class="${cardClasses.join(" ")}" tabindex="0" data-machine-id="${escapeHtml(machine.machineId)}">
      <div class="card-top">
        <div>
          <h3>${escapeHtml(machine.displayName)}</h3>
          <p class="card-meta">${escapeHtml(machine.machineType)} &middot; ${escapeHtml(machine.location)}</p>
        </div>
        <span class="pill ${pillClass}">${escapeHtml(pillText)}</span>
      </div>
      ${gaugesHtml}
      ${footerHtml}
      ${buildOee(tile)}
      ${reasonsHtml}
    </article>`;
}

function updateSummary(tiles) {
  const counts = { normal: 0, warning: 0, critical: 0, stale: 0 };
  for (const tile of tiles) {
    if (tile.isStale || !tile.latestReading) {
      counts.stale += 1;
    } else {
      counts[levelName(tile.latestReading.alertLevel)] += 1;
    }
  }
  document.getElementById("count-normal").textContent = counts.normal;
  document.getElementById("count-warning").textContent = counts.warning;
  document.getElementById("count-critical").textContent = counts.critical;
  document.getElementById("count-stale").textContent = counts.stale;
}

/* -------------------- history panel -------------------- */

async function loadHistory(machineId) {
  const response = await fetch(`/api/machines/${encodeURIComponent(machineId)}/readings?take=${historyTake}`);
  if (!response.ok) return;

  const readings = await response.json();
  document.getElementById("history-title").textContent = machineId;
  document.getElementById("history-hint").hidden = true;
  document.getElementById("history-table").hidden = false;

  document.getElementById("history-body").innerHTML = readings.map(reading => `
    <tr>
      <td>${formatTime(reading.recordedAtUtc)}</td>
      <td>${reading.spindleTemperatureCelsius}</td>
      <td>${reading.spindleLoadPercent}</td>
      <td>${reading.vibrationMillimetersPerSecond}</td>
      <td>${escapeHtml(phaseLabel(reading.phase) ? `${reading.status}, ${phaseLabel(reading.phase)}` : reading.status)}</td>
      <td><span class="pill ${levelName(reading.alertLevel)}">${escapeHtml(reading.alertLevel)}</span></td>
    </tr>`).join("");
}

/* -------------------- the poll loop -------------------- */

async function refresh() {
  try {
    if (!thresholds) {
      const thresholdResponse = await fetch("/api/thresholds");
      thresholds = await thresholdResponse.json();
    }

    const response = await fetch("/api/dashboard");
    if (!response.ok) throw new Error("Dashboard returned " + response.status);
    const tiles = await response.json();

    const grid = document.getElementById("machine-grid");
    grid.innerHTML = tiles.length === 0
      ? `<div class="empty-state">No machines registered yet. POST one to /api/machines.</div>`
      : tiles.map(buildCard).join("");

    updateSummary(tiles);
    if (selectedMachineId) await loadHistory(selectedMachineId);
    setLive(true, "Live, updated " + new Date().toLocaleTimeString());
  } catch (error) {
    console.error(error);
    setLive(false, "Lost connection, retrying...");
  }
}

// one click handler on the grid instead of one per card, cards get redrawn every poll anyway
function onGridActivate(event) {
  if (event.type === "keydown" && event.key !== "Enter" && event.key !== " ") return;
  const card = event.target.closest(".machine-card");
  if (!card) return;
  if (event.type === "keydown") event.preventDefault();
  selectedMachineId = card.dataset.machineId;
  refresh();
}

document.getElementById("machine-grid").addEventListener("click", onGridActivate);
document.getElementById("machine-grid").addEventListener("keydown", onGridActivate);

refresh();
setInterval(refresh, pollIntervalMilliseconds);
