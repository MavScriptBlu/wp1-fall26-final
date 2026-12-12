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

// OEE block: the big number and a bar first, then the three parts it's made of
function buildOee(tile) {
  const reading = tile.latestReading;
  if (!reading || reading.shiftPartCount === null || reading.shiftPartCount === undefined) return "";

  const goodParts = reading.shiftPartCount - reading.shiftScrapCount;
  const partsText = `${goodParts} good, ${reading.shiftScrapCount} scrap this shift`;
  if (!tile.oee) {
    return `<div class="card-oee"><p class="oee-waiting"><span class="oee-label">OEE</span> shows up after the first part. ${partsText}</p></div>`;
  }

  const oee = tile.oee;
  const stopped = reading.status !== "Running";
  return `
    <div class="card-oee${stopped ? " is-stopped" : ""}">
      <div class="oee-head">
        <span class="oee-label">${stopped ? "OEE this shift" : "OEE"}</span>
        <span class="oee-number">${percent(oee.overall)}</span>
        <div class="oee-bar" aria-hidden="true"><div class="oee-fill" style="width:${percent(oee.overall)}"></div></div>
      </div>
      <p class="oee-parts">
        <span>Availability <strong>${percent(oee.availability)}</strong></span>
        <span>Performance <strong>${percent(oee.performance)}</strong></span>
        <span>Quality <strong>${percent(oee.quality)}</strong></span>
      </p>
      <p class="oee-parts">${partsText}</p>
      ${stopped ? `<p class="oee-stopped">${escapeHtml(stoppedText(reading.status, tile.statusSinceUtc))}</p>` : ""}
    </div>`;
}

// "Down 14 min, availability dropping" so a high quality number next to a red lamp makes sense
function stoppedText(status, sinceIso) {
  if (!sinceIso) return `${status}, availability dropping`;
  const minutes = Math.max(0, Math.floor((Date.now() - new Date(sinceIso).getTime()) / 60000));
  const howLong = minutes < 1 ? "under a minute" : minutes < 60 ? `${minutes} min` : `${Math.floor(minutes / 60)} h ${minutes % 60} min`;
  return `${status} ${howLong}, availability dropping`;
}

function levelName(level) {
  return (level ?? "Normal").toString().toLowerCase();
}

// the words an operator sees, so the cards, the tally and the readings table all say the same thing
const statusWords = { normal: "Running clean", warning: "Needs a look", critical: "Check it now", stale: "Not reporting" };

// what the machine is up to right now, in plain words
function activityText(reading) {
  if (reading.status === "Down") return "Down, spindle off";
  if (reading.status === "Idle") return "Idle, spindle off";
  const phase = phaseLabel(reading.phase);
  const rpmText = reading.spindleSpeedRpm > 0 ? ` at ${reading.spindleSpeedRpm.toLocaleString()} rpm` : ", spindle off";
  return phase ? `${phase}${rpmText}` : `Running${rpmText}`;
}

// red on top, amber, green on the bottom. Only the lamp for the current level is lit
function buildStackLight(level) {
  const lit = { critical: "on-red", warning: "on-amber", normal: "on-green" }[level] ?? "";
  return `
    <div class="stack-light" aria-hidden="true">
      <span class="lamp ${lit === "on-red" ? lit : ""}"></span>
      <span class="lamp ${lit === "on-amber" ? lit : ""}"></span>
      <span class="lamp ${lit === "on-green" ? lit : ""}"></span>
    </div>`;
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
      <span class="gauge-value">${value}<span class="gauge-unit">${escapeHtml(unit.trim())}</span></span>
      <span class="gauge-label">${escapeHtml(label)}</span>
    </div>`;
}

function buildCard(tile) {
  const machine = tile.machine;
  const reading = tile.latestReading;
  let level = reading ? levelName(reading.alertLevel) : "stale";
  if (tile.isStale) level = "stale";

  let gaugesHtml = `<p class="muted">Waiting on the first reading from this machine.</p>`;
  let activityHtml = "";
  let reasonsHtml = "";

  if (reading) {
    const isStopped = reading.status !== "Running";
    gaugesHtml = `<div class="gauges">
      ${buildGauge("Spindle temp", reading.spindleTemperatureCelsius, " C", gaugeMaximums.temperature,
        thresholds.spindleTemperatureWarningCelsius, thresholds.spindleTemperatureCriticalCelsius)}
      ${buildGauge("Spindle load", reading.spindleLoadPercent, "%", gaugeMaximums.load,
        thresholds.spindleLoadWarningPercent, thresholds.spindleLoadCriticalPercent, isStopped)}
      ${buildGauge("Vibration", reading.vibrationMillimetersPerSecond, " mm/s", gaugeMaximums.vibration,
        thresholds.vibrationWarningMillimetersPerSecond, thresholds.vibrationCriticalMillimetersPerSecond, isStopped)}
    </div>`;

    activityHtml = `<p class="card-activity">
      <span>${escapeHtml(activityText(reading))}</span>
      <time datetime="${escapeHtml(reading.recordedAtUtc)}">${formatTime(reading.recordedAtUtc)}</time>
    </p>`;

    if (reading.alertReasons && reading.alertReasons.length > 0) {
      reasonsHtml = `<ul class="reasons">${reading.alertReasons.map(reason => `<li>${escapeHtml(reason)}</li>`).join("")}</ul>`;
    }
  }

  const cardClasses = ["machine-card", "level-" + level];
  if (machine.machineId === selectedMachineId) cardClasses.push("selected");

  return `
    <article class="${cardClasses.join(" ")}" tabindex="0" data-machine-id="${escapeHtml(machine.machineId)}"
             aria-label="${escapeHtml(machine.displayName)}, ${statusWords[level]}">
      ${buildStackLight(level)}
      <div class="card-body">
        <div class="nameplate">
          <div>
            <h3>${escapeHtml(machine.displayName)}</h3>
            <p class="card-meta">${escapeHtml(machine.machineType)} in ${escapeHtml(machine.location)}</p>
          </div>
          <span class="status-word ${level}">${statusWords[level]}</span>
        </div>
        ${gaugesHtml}
        ${activityHtml}
        ${buildOee(tile)}
        ${reasonsHtml}
      </div>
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
  const card = document.querySelector(`.machine-card[data-machine-id="${CSS.escape(machineId)}"] h3`);
  document.getElementById("history-title").textContent = `Recent readings: ${card ? card.textContent : machineId}`;
  document.getElementById("history-hint").hidden = true;
  document.getElementById("history-table").hidden = false;

  document.getElementById("history-body").innerHTML = readings.map(reading => `
    <tr>
      <td>${formatTime(reading.recordedAtUtc)}</td>
      <td>${reading.spindleTemperatureCelsius}</td>
      <td>${reading.spindleLoadPercent}</td>
      <td>${reading.vibrationMillimetersPerSecond}</td>
      <td>${escapeHtml(activityText(reading))}</td>
      <td><span class="status-word ${levelName(reading.alertLevel)}">${statusWords[levelName(reading.alertLevel)]}</span></td>
    </tr>`).join("");
}

/* -------------------- shift board -------------------- */

// same changeovers the server uses for OEE: 6 AM, 2 PM and 10 PM shop time
const shopTimeZone = "America/Chicago";
const shifts = [
  { name: "1st shift", startHour: 6, hours: "6:00 AM to 2:00 PM" },
  { name: "2nd shift", startHour: 14, hours: "2:00 PM to 10:00 PM" },
  { name: "3rd shift", startHour: 22, hours: "10:00 PM to 6:00 AM" }
];

function shopClock() {
  const parts = new Intl.DateTimeFormat("en-US", { timeZone: shopTimeZone, hour: "numeric", minute: "numeric", hourCycle: "h23" })
    .formatToParts(new Date());
  const hour = Number(parts.find(part => part.type === "hour").value);
  const minute = Number(parts.find(part => part.type === "minute").value);
  return { hour, minute };
}

function updateShiftBoard() {
  const clock = shopClock();
  const currentShift = [...shifts].reverse().find(shift => clock.hour >= shift.startHour) ?? shifts[shifts.length - 1];

  const minutesIn = ((clock.hour - currentShift.startHour + 24) % 24) * 60 + clock.minute;
  const minutesLeft = Math.max(0, 8 * 60 - minutesIn);
  const percentDone = Math.min(100, Math.round((minutesIn / (8 * 60)) * 100));

  document.getElementById("shift-name").textContent = currentShift.name;
  document.getElementById("shift-hours").textContent =
    `${currentShift.hours}, ${Math.floor(minutesLeft / 60)} h ${minutesLeft % 60} m to go`;
  document.getElementById("shift-fill").style.width = percentDone + "%";
  const progress = document.getElementById("shift-progress");
  progress.setAttribute("aria-valuenow", String(percentDone));
  progress.setAttribute("aria-valuetext", `${percentDone}% through ${currentShift.name}`);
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
      ? `<div class="empty-state">No machines on the floor yet. Add one with a POST to /api/machines and it shows up here.</div>`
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

updateShiftBoard();
setInterval(updateShiftBoard, 30000);

refresh();
setInterval(refresh, pollIntervalMilliseconds);
