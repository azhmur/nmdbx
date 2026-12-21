# ctlogs: Certificate Transparency logs into nmdbx

A console tool that follows the Certificate Transparency logs Chrome trusts and stores their entries in an nmdbx
database as they're logged. It uses `nmdbx.Orm` for storage, which compresses the entities with
[LZ4.Managed](https://www.nuget.org/packages/LZ4.Managed).

```
dotnet run -c Release --project nmdbx.CtLogs -- run                  # follow all logs, from 1024 entries back
dotnet run -c Release --project nmdbx.CtLogs -- run --log Willow --log Elephant2027
dotnet run -c Release --project nmdbx.CtLogs -- status               # what's stored, per log
dotnet run -c Release --project nmdbx.CtLogs -- show 12 1077465343 --verify
dotnet run -c Release --project nmdbx.CtLogs -- bench Sycamore       # compare compression options on live entries
```

In a terminal, `run` shows a live table ([Spectre.Console](https://spectreconsole.net)): the totals, the logs most behind
and the busiest, and the latest messages. With `--plain`, or when the output is redirected, it writes a progress line
every 15 seconds instead.

Run `ctlogs --help`, or `ctlogs run --help` for a command, to see all the options. Each command is a class in
[`Commands`](Commands), with its options and arguments as properties.
[DotMake.CommandLine](https://www.nuget.org/packages/DotMake.CommandLine) turns those classes into
[System.CommandLine](https://www.nuget.org/packages/System.CommandLine) commands with a source generator. Stop with Ctrl+C or `--for <seconds>`. Either
way each log commits its buffered entries first, and the next run resumes every log where it stopped.

## Live dashboard

Run [CT Monitor](../nmdbx.CtLogs.Web) alongside the downloader. From the repository root, run each command
in a separate terminal with the same absolute database path.

```powershell
dotnet run -c Release --project nmdbx.CtLogs -- run --db "$PWD/ctlogs-live.mdbx"
dotnet run -c Release --project nmdbx.CtLogs.Web -- --db "$PWD/ctlogs-live.mdbx" --urls http://127.0.0.1:5177
```

Open [the dashboard](http://127.0.0.1:5177). The web app opens the current database format read-only. It
waits if the downloader hasn't created the file yet. Keep the server on loopback as it has no authentication.

The dashboard and [domain search](http://127.0.0.1:5177/search) share a read-only environment. If the writer
outgrows its memory mapping, the web app waits for active reads to finish and reopens the file automatically.
Every two seconds the server takes a short read transaction shared by all viewers. It reads the log records and
table statistics only. The browser polls `/api/stats` and shows the average rate of committed entries over the
last minute or since the page was opened or resumed, whichever is shorter. Buffered downloads appear on commit.
Pausing affects only that browser tab. **Live** indicates the monitor can read the database, even if the writer
is stopped. Lag is relative to the last recorded tree size.

Domain search shows the most recently stored certificates with metadata. Select a domain or search for an exact
DNS name. A wildcard like `*.example.com` is a separate search. Expand a result to see all its names, dates,
issuer, serial number and SHA-256 fingerprint. Search reads up to 20 results per transaction, newest IDs first.
The JSON endpoint is `/api/certificates?domain=example.com`. Pass the returned `next` ID as `before` for the next page.

Storage used includes table and index pages. The percentage in the chart is the fraction of the allocated file
those pages occupy. Per-log stored bytes count compressed records attributed to that log and exclude indexes
and chain certificates.

## What it downloads

- **Which logs:** the logs of the [v3 log list](https://www.gstatic.com/ct/log_list/v3/log_list.json) that are usable,
  qualified or read-only. The list is refreshed every 6 hours, so new logs are picked up while running.
- **Both APIs:** RFC 6962 logs (`get-sth`, `get-entries`) and tiled logs of the
  [static CT API](https://c2sp.org/static-ct-api) (`checkpoint`, data tiles, issuers). Since 2026 most new logs are
  tiled, including Google's and Let's Encrypt's.
- **Where it starts:** the latest `--backlog` entries of a log followed for the first time, 1024 by default.
  `--from-start` downloads whole logs instead, which means billions of entries and terabytes.
- **What isn't checked:** signatures of tree heads and checkpoints, and inclusion proofs. This is an archive, not a
  monitor that audits logs.

## How it's stored

| Table | Key | Holds |
|---|---|---|
| `logs` | log number, auto-incremented | the log's URL and API, and how far it's downloaded |
| `entries` | entry ID, auto-incremented | the timestamp, the leaf extensions, the logged certificate ID and the fingerprints of the chain certificates |
| `entries.Position` | unique index: log number << 40 \| index | the entry ID |
| `logged_certificates` | ID, auto-incremented | each certificate or precertificate once, with its `TBSCertificate` |
| `logged_certificate_ids` | the first 8 bytes of the certificate or precertificate's SHA-256 | the remaining 24 bytes of the SHA-256 and the ID, in fixed-length values |
| `certificate_metadata` | ID of the logged certificate | its subject, issuer, serial number, validity, and the DNS names and IP addresses of its subject alternative names |
| `certificate_metadata.Domains` | domain name | the IDs of all logged certificates and precertificates listing that name |
| `certificates` | SHA-256 | each chain certificate once |
| `nmdbx.dictionaries` | entity map and dictionary ID | the LZ4 dictionaries of `nmdbx.Orm`, one for each table it compresses |

- **Certificate deduplication:** a certificate or precertificate is submitted to several logs, 2–3 or more, so it's
  stored once under an ID found by its SHA-256 fingerprint (the one crt.sh shows), and each entry refers to that ID. The
  record holds what the leaves of all those entries have in common: the certificate, or the issuer key hash and `TBSCertificate`,
  plus the precertificate. The entry keeps only what's its own: the timestamp and the leaf's extensions, such as a tiled
  log's leaf index. A precertificate that a log turned into another `TBSCertificate` than the stored one, which RFC 6962
  doesn't allow, is caught by a check of the signed entry and stored in the entry itself, as are entries that can't be
  parsed.
- **Recent certificates:** `run` shares a cache of up to 1,048,576 fingerprints, IDs and signed-entry checks across
  all logs. While preparing batches, downloads reuse both committed IDs and recent misses. A miss uses the reserved
  ID zero and never supplies an entry's certificate ID. The writer rechecks misses in its transaction and publishes
  new IDs only after a successful commit. A hit refreshes the entry's age.
  Each of 64 partitions automatically reclaims older slots when full, keeping roughly the last million lookups
  and insertions across the cache. The native tables use about 64 MiB in total. Eviction leaves the database intact.
- **Certificate metadata:** what a logged certificate says, its names, issuer and validity, is parsed when it's stored
  and kept beside it, under the same ID, so it can be read without parsing the certificate. A certificate which can't
  be parsed has none.
- **Domain lookup:** `Store.FindCertificatesByDomain(txn, "example.com")` returns matching metadata once per
  certificate. Each result's `Id` is the key of its `LoggedCertificate`. The index covers every DNS alternative name,
  falling back to a DNS common name when there are no DNS alternatives. Lookups ignore case and a trailing dot.
  Search for `*.example.com` explicitly to find that wildcard. The first writable open of an existing format 5
  archive builds the domain index from stored metadata.
  Use the updated writer for subsequent downloads so the index stays current.
- **Chain deduplication:** chain certificates are stored once by SHA-256 and entries refer to them, since nearly every
  entry repeats one of a few hundred intermediates. Tiled logs already work this way.
- **Compression:** the tables are `Compressed` entities of `nmdbx.Orm`, which compresses each record with LZ4 and a
  dictionary of its table, trained with FastCover from 4,096 of the first 16,384 records it stores, and reads them back
  as usual. A logged
  certificate's signed entry and precertificate are in one record, so the `TBSCertificate`, which both contain, is
  stored about once, and its dictionary holds the structure and names common to certificates. The dictionary of the
  entries holds the fingerprints of the common chain certificates, which takes an entry from about 180 to 120 bytes.
  The metadata, text which repeats issuers and the shapes of names, gets a dictionary of its own: about 150 bytes a
  record on disk. The few hundred chain certificates never get a dictionary, and are compressed without one.
- **Exact round trip:** `show --verify` fetches an entry again and checks that the stored one is byte-for-byte what the
  log serves, including RFC 6962's `extra_data` rebuilt from the chain.
- **Append-only entries table:** entries are keyed by the order they're stored in, not by log and index. With entries
  of dozens of logs interleaved, keys by position insert into as many places in the B-tree and leave pages about a sixth
  full. Measured with 86 streams: 5,575 B/entry against 965 B/entry appended. The `Position` index finds entries by
  log and index.
- **Per-log transactions:** each log commits its own entries, buffered until there are `--commit-entries` of them
  (8,192 by default) or the oldest waited `--commit-interval` (30 s by default), and when it stops. libmdbx allows one
  write transaction at a time, so logs take turns through an async gate, which blocks no thread while waiting. Buffering
  reduces the number of commits and disk syncs.
- **Failure isolation:** a commit that fails affects only its log, which drops its buffer and downloads again from its
  stored position. A full disk or a damaged database stops all logs.
- **Crash consistency:** each log's progress is updated in the same transaction as its entries, so a crash can't lose or
  duplicate entries, and a duplicate would fail on the unique `Position` index.

Measured with format 4 over about 400,000 recent entries of all logs, 2,048 from each, in which each certificate or precertificate
was in 3.2 entries on average:

| Per entry | Bytes |
|---|---|
| As the logs serve it (leaf, precertificate, chain) | 4,630 |
| Each entry storing its own compressed leaf and precertificate | ~1,000 (×4.6) |
| Certificates stored once, entries by fingerprint | ~400 (×11.5) |
| On disk: entries and logged-certificate pages, with their indexes | ~520 |

The duplication depends on what's downloaded: following all logs, as `run` does, finds most certificates in 2–4 of
them, while one log alone shares nothing. This version uses database format 5. Download into a new database if you have
an archive in an earlier format.

`bench` reproduces the comparison: LZ4 HC is only about 1% smaller than the fast mode and 4–10× slower, while the
dictionary saves about 40%. Trained with FastCover from thousands of entries, it's 4–7% smaller again than the
earlier dictionary of samples concatenated up to 64 KB, which held only the last 30 or so of them: on 2,048 recent
entries of five logs, 630–690 B against 675–730 B. The gain levels off at about 4,096 samples.

## Being a polite client

- **User-Agent:** set a contact in it, e.g. `--user-agent "ctlogs (you@your-domain.org)"`, and `run` warns if it has
  none. Sunlight logs (Geomys and others) rate-limit only clients without an email address, URL or GitHub link in their
  User-Agent, and all such clients share one bucket of 75 requests/s: when it's saturated by others, no pacing gets
  anonymous requests through.
- **Rate limits:** requests to a site, such as all the logs under geomys.org, are limited to `--per-site` at a time, 2
  by default. After a 429 or 503, the host's other requests pause until its `Retry-After`, or a second, instead of
  collecting a 429 each, and each request retries with its own exponential backoff. The count of throttled requests is
  in the progress.
- **Lagging logs:** some logs serve their latest entries or tiles shortly after their tree head includes them. That
  isn't an error: the tool retries every few seconds, and reports a log that stays stalled.
