# nmdbx

.NET bindings for [libmdbx](https://libmdbx.dqdkfa.ru), a fast, compact, embedded transactional key-value database.

Targets .NET 10 and .NET 8, and ships native libmdbx builds for `linux-x64`, `linux-arm64`, `win-x64`, `win-arm64` and `osx-arm64`.

```
dotnet add package nmdbx
```

Package versions follow libmdbx: `0.15.0.N` is the N-th release of the bindings over libmdbx 0.15.0.

On C# 12, the default language version of .NET 8 projects, `txn.OpenMap(null)`, `CreateMap(null)` and
`OpenMapAccede(null)` don't compile, since `null` matches both the string and the binary-name overloads. Open the main
map with `txn.OpenMap()`, or cast the name: `txn.OpenMapAccede((string?)null)`. C# 13 and later pick the string
overload.

## API and examples

The API is ported from the libmdbx C++ API (`mdbx.h++`) and keeps its structure and names in .NET style. If you know
the C++ API or its documentation, the same concepts map directly:

| libmdbx C++                                    | nmdbx                                        |
|------------------------------------------------|----------------------------------------------|
| `mdbx::env_managed`                            | `Env`                                        |
| `env::operate_parameters`, `create_parameters` | `OperateParameters`, `CreateParameters`      |
| `env.start_read()`, `env.start_write()`        | `env.StartRead()`, `env.StartWrite()`        |
| `txn.create_map()`, `txn.open_map()`           | `txn.CreateMap()`, `txn.OpenMap()`           |
| `txn.insert()`, `txn.upsert()`, `txn.get()`    | `txn.Insert()`, `txn.Upsert()`, `txn.Get()`  |
| `txn.insert_reserve()`, `upsert_reserve()`     | `txn.InsertReserve()`, `UpsertReserve()`     |
| `txn.open_cursor()`                            | `txn.OpenCursor()`                           |
| `mdbx::key_mode`, `mdbx::value_mode`           | `KeyMode`, `ValueMode`                       |
| `mdbx::exception` subclasses                   | `MdbxException` subclasses                   |

The raw C API (`mdbx.h`) is also available through the `Native` class for anything the high-level API doesn't cover.

The [`nmdbx.Examples`](nmdbx.Examples) project ports the libmdbx C++ examples (`examples/c++/` in the
[libmdbx repository](https://sourcecraft.dev/dqdkfa/libmdbx)) one-to-one, keeping their numbers and names: from
`01-hello` and CRUD basics through cursors, dupsort, indexes, geometry, sync modes, multithreading, GC and readers lag,
to common patterns such as queues, ring buffers and replication. Each file notes which C++ example it ports, and the
few that can't be ported (for example, `fork()` handling) explain why. Run one by name, or all of them:

```
dotnet run --project nmdbx.Examples -- 01-hello
dotnet run --project nmdbx.Examples -- all
```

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
using nmdbx;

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

## Logging

libmdbx logs messages at `MDBX_LOG_NOTICE` and above by default. It writes them to stderr, or on Windows to the
debugger output when a debugger is attached. Creating a database and filling it prints lines like these:

```
dxb_read_header:20012 read meta: empty file (38, Reached the end of the file.)
dxb_set_readahead:20399 readahead ON 0..3
gc_alloc_ex:23299 try growth datafile to 4096 pages (+4032), pending-txnid 4, gc-reclaiming detent 0 (...)
```

To hide them, raise the log level once at startup, before opening an environment. The setting applies to the whole
process.

```csharp
using nmdbx;

Native.mdbx_setup_debug(MDBX_log_level.MDBX_LOG_WARN, MDBX_debug_flags.MDBX_DBG_DONTCHANGE,
    Native.MDBX_LOGGER_DONTCHANGE);
```

`MDBX_LOG_WARN` keeps warnings and errors. `MDBX_LOG_ERROR` also hides warnings, and `MDBX_LOG_FATAL`, the lowest level,
keeps only the message libmdbx logs before it aborts the process.

To send the messages to your own logger instead, install a callback with `mdbx_setup_debug_nofmt()`. Keep the delegate
and the buffer alive while the callback is installed:

```csharp
using System.Runtime.InteropServices;
using nmdbx;

static class MdbxLog
{
    const int BufferSize = 1024;

    static readonly Native.MDBX_debug_func_nofmt Callback = Write;
    static readonly nint Buffer = Marshal.AllocHGlobal(BufferSize);

    public static void Install(MDBX_log_level level)
        => Native.mdbx_setup_debug_nofmt(level, MDBX_debug_flags.MDBX_DBG_DONTCHANGE, Callback, Buffer, BufferSize);

    static void Write(MDBX_log_level level, nint function, int line, nint msg, uint length)
        => Console.Error.Write($"mdbx {level}: {Marshal.PtrToStringUTF8(msg, (int)length)}");
}
```

## Other .NET bindings for libmdbx

- [mdbx.NET](https://github.com/wangjia184/mdbx.NET): the oldest binding, published on NuGet as [`mdbx.NET`](https://www.nuget.org/packages/mdbx.NET); not updated since 2018.
- [Libmdbx.Net](https://github.com/igor-sidorovich/Libmdbx.Net)
- [libmdbx-dotnet](https://github.com/Mithril-mine/libmdbx-dotnet): P/Invoke bindings with a high-level API (documentation in Russian).

## License

[Apache License 2.0](LICENSE.txt), the same as libmdbx. The package includes libmdbx binaries; see [NOTICE.txt](NOTICE.txt) for its notice.
