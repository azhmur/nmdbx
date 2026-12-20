# nmdbx.Benchmarks

[BenchmarkDotNet](https://benchmarkdotnet.org) benchmarks of nmdbx and nmdbx.Orm. Each database benchmark fills a fresh database
in a temporary directory with 65,536 records per map: UTF-8 keys, integer keys, `Item` entities without indexes and
`Person` entities with three indexes.

| Class | Measures |
|---|---|
| `PointReadBenchmarks` | Single gets and cursor seeks in one long read transaction, by byte, string and integer keys, and two trivial native calls that show the overhead of the binding alone |
| `TransactionBenchmarks` | Short read transactions reading one record, raw and through the ORM |
| `ScanBenchmarks` | Full scans per record: cursor moves, cursor batches, ORM enumeration, an index range |
| `WriteBenchmarks` | Raw puts and ORM upserts per record, in write transactions which are aborted, so no commit or disk sync |
| `NativeHashTableBenchmarks` | Hits, misses and slot reuse with one million 32-byte hashes at different occupancy levels in native memory |

Run them in Release, all or by filter:

```
dotnet run -c Release --project nmdbx.Benchmarks -- --filter *
dotnet run -c Release --project nmdbx.Benchmarks -- --filter *PointRead*
```

For a quick, less precise pass, add `--job short`. Compare results only from the same machine.
