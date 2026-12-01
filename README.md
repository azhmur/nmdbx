# nmdbx

.NET bindings for [libmdbx](https://libmdbx.dqdkfa.ru), a fast, compact, embedded transactional key-value database.

Targets .NET 10 and ships native libmdbx builds for `linux-x64`, `linux-arm64`, `win-x64`, `win-arm64` and `osx-arm64`.

```
dotnet add package nmdbx
```

Package versions follow libmdbx: `0.15.0.N` is the N-th release of the bindings over libmdbx 0.15.0.

## Reading values

`Txn.Get()` and cursor reads return borrowed spans. Use them inside the transaction, before its next update.
Discard them before `ParkReading()`, even with automatic unparking enabled. A writer can reclaim the parked
snapshot's pages. Read fresh spans after resuming.

Use `GetCopy()` when you need the value after the transaction ends. With an open environment and an existing key,
the byte array in this example stays valid after the `using` block.

```csharp
byte[] value;
using (var txn = env.StartRead())
{
    value = txn.GetCopy(txn.OpenMap(), "key");
}

// Use value here.
```

Use `TryGetCopy()` for keys that may be missing, or `ToArray()` to keep a cursor key or value.

## Reusing handles

Use a `MapHandle` only with transactions and cursors from the open environment that supplied it. Different environments
can assign the same numeric ID to different maps, so mixing handles can silently read or write the wrong map. Open the
map again after reopening the database.

For `Txn.CloneTo(target)`, use a separate read-only transaction from the source transaction's environment. For
`Cursor.Renew(txn)`, use a transaction from the environment in which the cursor was opened.

## Closing an environment

Dispose all cursors and finish all transactions before calling `Env.Close()` or `Env.Dispose()`. Let other threads finish
using the environment first. Closing releases the database's memory mapping, so using a live cursor or transaction
afterward can crash the process.

Nest the cursor and transaction scopes inside the environment's scope.

```csharp
using libmdbx;

using var env = new Env(path, new OperateParameters());
using (var txn = env.StartRead())
{
    using var cursor = txn.OpenCursor(txn.OpenMap());
    // Read from the cursor here.
}
env.Close();
```

Use `Close()` to receive native close errors. If it throws `SomethingBusyException`, the environment stays open. Let the
writer finish on the thread that started it, then retry `Close()`.

## Other .NET bindings for libmdbx

- [mdbx.NET](https://github.com/wangjia184/mdbx.NET): the oldest binding, published on NuGet as [`mdbx.NET`](https://www.nuget.org/packages/mdbx.NET); not updated since 2018.
- [Libmdbx.Net](https://github.com/igor-sidorovich/Libmdbx.Net)
- [libmdbx-dotnet](https://github.com/Mithril-mine/libmdbx-dotnet): P/Invoke bindings with a high-level API (documentation in Russian).

## License

[Apache License 2.0](LICENSE.txt), the same as libmdbx. The package includes libmdbx binaries; see [NOTICE.txt](NOTICE.txt) for its notice.
