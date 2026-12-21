const domain = new URLSearchParams(location.search).get("domain");
const list = byId("certList");
const more = byId("more");
let before = null;
byId("domain").value = domain ?? "";
byId("clearDomain").hidden = domain === null;
if (domain !== null) show("resultTitle", "Results for " + domain);

function domainLink(name) {
  const link = element("a", name);
  link.href = "/search?" + new URLSearchParams({ domain: name });
  return link;
}

function field(container, label, value) {
  container.append(element("dt", label), element("dd", value || "—"));
}

function certificateRow(item) {
  const m = item.metadata;
  const row = element("details", undefined, "certificate");
  const summary = element("summary");
  const identity = element("span");
  const primary = m.dnsNames[0] || m.domains[0];
  if (domain === null && primary) identity.append(domainLink(primary));
  else identity.append(element("b", primary || m.subject || "Unnamed certificate"));
  if (m.dnsNames.length > 1) identity.append(element("span", "+" + (m.dnsNames.length - 1), "extra"));
  identity.append(element("small", item.type + " · #" + m.id));
  const issuer = element("span", m.issuer || "—", "issuer");
  issuer.title = m.issuer;
  const dates = element("span");
  dates.append(element("small", Date.now() > m.notAfter ? "Expired" : "Expires"),
    new Date(m.notAfter).toLocaleDateString(undefined, { dateStyle: "medium" }));
  summary.append(identity, issuer, dates, element("span", "⌄", "expand"));
  const info = element("dl");
  field(info, "Subject", m.subject);
  field(info, "Issuer", m.issuer);
  field(info, "Valid from", new Date(m.notBefore).toUTCString());
  field(info, "Valid until", new Date(m.notAfter).toUTCString());
  field(info, "Serial number", m.serialNumber);
  field(info, "SHA-256", item.fingerprint);
  const names = element("dd", undefined, "names");
  for (const name of new Set(m.dnsNames.length ? m.dnsNames : m.domains)) {
    if (name) names.append(domainLink(name));
  }
  if (names.childElementCount) info.append(element("dt", "Domain names"), names);
  if (m.ipAddresses.length) field(info, "IP addresses", m.ipAddresses.join(", "));
  row.append(summary, info);
  return row;
}

async function load() {
  more.disabled = true;
  const params = new URLSearchParams();
  if (domain !== null) params.set("domain", domain);
  if (before !== null) params.set("before", before);
  try {
    const response = await fetch("/api/certificates?" + params);
    const data = await response.json();
    if (!response.ok) {
      show("searchMessage", data.detail || "Search unavailable.");
      byId("searchMessage").hidden = false;
      connection(response.status === 400 ? "Read-only" : "Unavailable");
      return;
    }
    show("source", data.database);
    show("format", " · Format " + data.format);
    connection("Read-only", true);
    if (domain !== null) show("resultTitle", "Results for " + data.domain);
    byId("matches").hidden = false;
    show("matches", format(data.total));
    byId("searchMessage").hidden = data.items.length > 0;
    if (!data.items.length) {
      show("searchMessage", domain === null ? "No certificates with metadata have been stored yet."
        : "No certificates found for this exact domain.");
    }
    for (const item of data.items) list.append(certificateRow(item));
    before = data.next;
    byId("moreRow").hidden = before === null;
    show("shown", format(list.childElementCount) + " of " + format(data.total) + " certificates");
  } catch {
    connection("Offline");
    show("searchMessage", "Could not load certificates. Try again.");
    byId("searchMessage").hidden = false;
  } finally {
    more.disabled = false;
  }
}

more.onclick = load;
load();
