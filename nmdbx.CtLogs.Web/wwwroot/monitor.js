"use strict";

const byId = id => document.getElementById(id);
const number = new Intl.NumberFormat("en-US");
const format = value => number.format(value);
const bytes = value => {
  const unit = Math.min(4, Math.floor(Math.log10(Math.max(1, value)) / 3));
  return (value / 1000 ** unit).toLocaleString("en-US", { maximumFractionDigits: 2 })
    + " " + ["B", "KB", "MB", "GB", "TB"][unit];
};
const sum = (items, key) => items.reduce((total, item) => total + (item[key] ?? 0), 0);
const show = (id, value) => byId(id).textContent = value;
function element(tag, text, className) {
  const node = document.createElement(tag);
  if (text !== undefined) node.textContent = text;
  if (className) node.className = className;
  return node;
}

let metric = "entries", sort = "entries", direction = -1, page = 0;
let logs = [], paused = false, previous = null;
const samples = [], pageSize = 12;

function operators() {
  const totals = new Map();
  for (const log of logs) {
    const name = log.operator || "Unknown";
    totals.set(name, (totals.get(name) ?? 0) + log[metric]);
  }
  const top = [...totals].sort((a, b) => b[1] - a[1]).slice(0, 6);
  const bars = byId("bars");
  bars.replaceChildren();
  if (!top.length) bars.append(element("div", "Waiting for logs", "empty"));
  for (const [name, value] of top) {
    const row = element("div", undefined, "bar");
    const track = element("div", undefined, "track");
    const bar = element("div");
    bar.style.width = (100 * value / (top[0][1] || 1)) + "%";
    track.append(bar);
    const label = element("span", name);
    label.title = name;
    row.append(label, track, element("span", metric === "entries" ? format(value) : bytes(value)));
    bars.append(row);
  }
}

function storage(stats) {
  const colors = { Certificates: "#10a597", Entries: "#567ee5", Indexes: "#9270db", Metadata: "#efad42", Other: "#b9c5d6" };
  const used = Object.values(stats.storage).reduce((sum, value) => sum + value, 0);
  show("storage", bytes(used));
  const raw = sum(stats.logs, "rawBytes");
  show("ratio", raw && used ? bytes(raw) + " served · " + (raw / used).toFixed(1) + "× ratio" : "No entries served");
  show("used", stats.fileBytes ? Math.round(100 * used / stats.fileBytes) + "%" : "—");
  byId("donut").replaceChildren();
  byId("legend").replaceChildren();
  let offset = 0;
  for (const [name, color] of Object.entries(colors)) {
    const size = stats.storage[name] || 0;
    const part = used ? 100 * size / used : 0;
    const arc = document.createElementNS("http://www.w3.org/2000/svg", "circle");
    const length = Math.max(0, part - 0.55);
    const attrs = { cx: 60, cy: 60, r: 51, pathLength: 100, stroke: color,
      "stroke-dasharray": length + " " + (100 - length), "stroke-dashoffset": -offset };
    for (const [key, value] of Object.entries(attrs)) arc.setAttribute(key, value);
    byId("donut").append(arc);
    offset += part;
    const row = element("div", undefined, "legend-row");
    const dot = element("span", undefined, "swatch");
    dot.style.background = color;
    row.append(dot, element("span", name), element("span", bytes(size), "legend-value"));
    byId("legend").append(row);
  }
}

function renderTable() {
  const query = byId("query").value.trim().toLowerCase();
  const filter = byId("filterBy").value;
  const results = logs.filter(log => (!filter || filter === log.status)
    && (log.name + " " + log.operator).toLowerCase().includes(query));
  results.sort((a, b) => {
    const left = a[sort] ?? -1, right = b[sort] ?? -1;
    return direction * (typeof left === "string" ? left.localeCompare(right) : left - right)
      || a.number - b.number;
  });
  page = Math.min(page, Math.max(0, Math.ceil(results.length / pageSize) - 1));
  const start = page * pageSize;
  show("count", format(results.length));
  show("range", results.length ? (start + 1) + "–" + Math.min(start + pageSize, results.length)
    + " of " + format(results.length) + " logs" : "0 logs");
  byId("prev").disabled = !page;
  byId("next").disabled = start + pageSize >= results.length;
  const rows = byId("rows");
  rows.replaceChildren();
  if (!results.length) {
    const cell = element("td", logs.length ? "No logs match these filters." : "No logs recorded yet.", "empty");
    cell.colSpan = 7;
    rows.insertRow().append(cell);
  }
  for (const log of results.slice(start, start + pageSize)) {
    const row = rows.insertRow();
    const name = element("td", log.name || "Log #" + log.number);
    name.title = "#" + log.number + " · " + log.operator + " · " + log.state;
    const status = element("td");
    status.append(element("span", log.status, "status " + (log.behind === null ? "" : log.behind ? "lagging" : "current")));
    const entries = element("td", format(log.entries));
    entries.title = "Next index " + format(log.nextIndex) + " · Tree size " + format(log.treeSize);
    const stored = element("td", bytes(log.storedBytes));
    stored.title = bytes(log.rawBytes) + " served";
    const date = new Date(log.updatedAt);
    const last = element("td", log.updatedAt ? date.toLocaleString(undefined,
      { month: "short", day: "numeric", hour: "2-digit", minute: "2-digit", second: "2-digit" }) : "Never");
    if (log.updatedAt) last.title = date.toLocaleString();
    row.append(name, element("td", log.api), status, entries,
      element("td", log.behind === null ? "—" : format(log.behind)), stored, last);
  }
  for (const button of document.querySelectorAll("[data-sort]")) {
    button.parentNode.setAttribute("aria-sort", button.dataset.sort !== sort ? "none"
      : direction === 1 ? "ascending" : "descending");
  }
}

function render(reading) {
  const stats = reading.stats;
  const now = Date.parse(reading.sampledAt);
  show("updated", "Updated " + new Date(now).toLocaleTimeString());
  if (previous?.transaction !== stats.transaction) {
    logs = stats.logs.map(log => ({ ...log, status: log.behind === null ? "Pending" : log.behind ? "Behind" : "Up to date" }));
    show("entries", format(stats.entries));
    show("certificates", format(stats.certificates));
    show("metadata", format(stats.metadata) + " with metadata");
    show("logs", format(logs.length));
    const current = logs.filter(log => log.behind === 0).length;
    show("behind", format(current) + " up to date · " + format(sum(logs, "behind")) + " entries behind");
    show("details", "Format " + stats.format + " · Transaction " + format(stats.transaction)
      + " · " + bytes(stats.fileBytes) + " file · " + format(stats.chains) + " chain certificates");
    storage(stats);
    operators();
    renderTable();
    previous = stats;
  }

  // Use sample timestamps, including idle intervals, so a burst represents committed entries only.
  if (samples.length && stats.entries < samples.at(-1).entries) samples.length = 0;
  if (samples.at(-1)?.time !== now) samples.push({ time: now, entries: stats.entries });
  while (samples.length > 1 && samples[1].time <= now - 60000) samples.shift();
  const elapsed = (now - samples[0].time) / 1000;
  show("rate", elapsed > 0 ? format(Math.round((stats.entries - samples[0].entries) / elapsed)) + " entries/s"
    : "Measuring rate…");
  byId("rate").title = "Average committed entries over the last " + Math.round(elapsed) + " seconds";
  byId("dashboard").hidden = false;
}

function connection(text, live = false) {
  show("connection", text);
  byId("connection").className = live ? "live" : "";
}

let timer, request;
async function refresh() {
  const controller = new AbortController();
  request = controller;
  try {
    const response = await fetch("/api/stats", { signal: controller.signal });
    if (!response.ok) throw new Error("HTTP " + response.status);
    const reading = await response.json();
    if (controller.signal.aborted) return;
    show("source", reading.database);
    if (reading.stats) {
      render(reading);
      byId("error").hidden = true;
      connection("Live", true);
    } else {
      byId("dashboard").hidden = true;
      show("updated", "");
      show("error", reading.error);
      byId("error").hidden = false;
      connection("Waiting");
      previous = null;
      samples.length = 0;
    }
  } catch (error) {
    if (controller.signal.aborted) return;
    connection("Offline");
    show("error", "Live updates unavailable. Retrying in 2 seconds.");
    byId("error").hidden = false;
  } finally {
    if (!paused && request === controller) timer = setTimeout(refresh, 2000);
  }
}
byId("toggle").onclick = () => {
  paused = !paused;
  document.querySelector("#toggle use").setAttribute("href", paused ? "#play" : "#pause");
  document.querySelector("#toggle span").textContent = paused ? "Resume" : "Pause";
  if (paused) {
    clearTimeout(timer);
    request?.abort();
    connection("Paused");
  } else {
    samples.length = 0;
    refresh();
  }
};
for (const button of document.querySelectorAll("[data-key]")) {
  button.onclick = () => {
    metric = button.dataset.key;
    for (const item of document.querySelectorAll("[data-key]")) item.setAttribute("aria-pressed", item === button);
    operators();
  };
}
for (const button of document.querySelectorAll("[data-sort]")) {
  button.onclick = () => {
    const key = button.dataset.sort;
    direction = key === sort ? -direction : ["name", "api", "status"].includes(key) ? 1 : -1;
    sort = key;
    page = 0;
    renderTable();
  };
}
byId("query").oninput = byId("filterBy").onchange = () => { page = 0; renderTable(); };
byId("prev").onclick = () => { page--; renderTable(); };
byId("next").onclick = () => { page++; renderTable(); };
if (location.pathname === "/search") {
  document.title = "CT Monitor · Domain search";
  byId("searchLink").setAttribute("aria-current", "page");
  byId("domainSearch").hidden = false;
  import("./search.js");
} else {
  byId("overviewLink").setAttribute("aria-current", "page");
  byId("overview").hidden = false;
  refresh();
}
