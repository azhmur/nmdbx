# nmdbx

.NET bindings for [libmdbx](https://libmdbx.dqdkfa.ru), a fast, compact, embedded transactional key-value database.

Targets .NET 10, and ships native libmdbx builds for `linux-x64`, `linux-arm64`, `win-x64`, `win-arm64` and `osx-arm64`.

```
dotnet add package nmdbx
```

Package versions follow libmdbx: `0.15.0.N` is the N-th release of the bindings over libmdbx 0.15.0.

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

The [`nmdbx.CtLogs`](nmdbx.CtLogs) console tool is a larger example of `nmdbx.Orm`: it follows the Certificate
Transparency logs and stores their entries with deduplicated chains and LZ4 compression, about 940 bytes per entry on
disk against about 4,550 as served.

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

## Entities (nmdbx.Orm)

The `nmdbx.Orm` package stores objects in maps. Each object is serialized with
[MessagePack for C#](https://github.com/Cysharp/MessagePack-CSharp) v4 and keyed by its primary key. A source
generator creates the mapping at compile time, so nmdbx.Orm uses no reflection. The package includes MessagePack with
its own source generator and analyzers.

```
dotnet add package nmdbx.Orm
```

Mark a `partial` type with `[NmdbxEntity("map name")]` and exactly one property or field with `[NmdbxPrimaryKey]`.
The type must also be serializable by MessagePack, for example with `[MessagePackObject]` and `[Key]`. The key is
stored only as the map key, so leave it out of the value with `[IgnoreMember]`:

```csharp
using MessagePack;
using nmdbx;
using nmdbx.Orm;

[NmdbxEntity("users")]
[MessagePackObject]
public partial class User
{
    [IgnoreMember, NmdbxPrimaryKey]
    public long Id { get; set; }

    [Key(0)]
    public string Name { get; set; } = "";
}

// Each entity type has its own named map.
using var env = new Env(path, new CreateParameters(), new OperateParameters { MaxMaps = 16 });

using (var txn = env.StartWrite())
{
    var users = txn.Table<User>();
    users.Insert(new User { Id = 1, Name = "Ann" });
    users.Upsert(new User { Id = 2, Name = "Bob" });
    txn.Commit();
}

using (var txn = env.StartRead())
{
    var users = txn.Table<User>();
    var ann = users.Get(1L);
    foreach (var user in users.All())
    {
        Console.WriteLine(user.Name);
    }
}
```

`EntityTable<TEntity>` has `Insert`, `TryInsert`, `Upsert`, `Update`, `Get`, `TryGet`, `Contains`, `Erase`, `All`,
`Count` and `Clear`. They behave like the `Txn` methods of the same names: `Insert` throws `KeyExistsException`, while
`Update` and `Get` throw `NotFoundException`. Pass a key of the exact type of the primary key: `Get(1L)` for a `long`
key, since `Get(1)` passes an `int` and throws `ArgumentException`. The returned entities are copies, so they stay
valid after the transaction ends.

`EntityTable<T>` and `EntityIndex<T, TValue>` are small structs tied to their transaction, so getting them is cheap.
Reads, and writes of entities without collection indexes, allocate only the entities they return or must read:

- **Tables:** `txn.Table<T>()` allocates nothing. The first table of an entity with indexes in a read-write transaction
  allocates one small array of index map handles, which later tables in the same transaction reuse. A table remembers
  the maps it opened for its transaction, so don't drop or rename an entity's maps in a transaction that uses its table.
- **Lookups:** `Get`, `TryGet`, `Contains` and index lookups allocate only the returned entity. A string key, even a
  long one, is encoded on the stack or into a pooled buffer. If it isn't stored in the value, `Get` gives the entity
  the caller's string instead of decoding a new one.
- **Enumerations:** `All()`, `Find()` and `Range()` return struct enumerables that reuse a cursor, so a `foreach`
  allocates only the entities. LINQ methods box the enumerator: about 150 bytes for a table and 250 for an index, per
  call. In a read-only transaction, `All()` reads the records in batches of 64, which makes a full scan about a third
  faster; don't park the transaction while enumerating. A read-write transaction reads one record per step, so a
  `foreach` can update the entities it enumerates.
- **Writes:**
  - Rewriting an unchanged entity writes and allocates nothing.
  - Writes to an entity with indexes allocate only the stored entity they read to find the old index values.
  - Collection indexes compare elements in pooled buffers, and the generated code enumerates each collection by its
    own type. A `List<T>`, array, `HashSet<T>` or `ImmutableArray<T>` doesn't box its enumerator, but a member typed
    as an interface, such as `IReadOnlyList<T>`, does.

To scan many entities without creating one per step, add `.Reusing()` to `All()`, `Find()` or `Range()`. Every step
then deserializes into the same instance, optionally one you pass, as in `.Reusing(person)`:

```csharp
long total = 0;
foreach (var person in people.ByCity.Find("Paris").Reusing())
{
    total += person.Age ?? 0;   // use it here; the next step overwrites it
}
```

MessagePack overwrites the members in place and refills collections such as `List<T>`, so only strings and other
immutable members are still allocated. In a benchmark of 100 entities with three collections each, the allocations
went from 50 KB to 10 KB. Keep these rules:

- **Don't keep the instance:** use it before the next step, and copy what you need. Don't collect the enumeration into
  a list, which would hold the same object many times.
- **Missing members:** a member that the stored data lacks, for example one added to the type after the entity was
  written, keeps the previous entity's value.
- **Positional records:** they can't be filled in place, so each step still creates a new one.

A write transaction creates the entity's map if it doesn't exist. A read-only transaction treats a missing map as an
empty table. `All()` returns entities in key order:

| Primary key type                   | Order                                                      |
|------------------------------------|------------------------------------------------------------|
| `int`, `uint`, `long`, `ulong`     | Numeric. The map uses `KeyMode.Ordinal` keys.              |
| `string`                           | Ordinal (UTF-8 bytes, which is Unicode code point order).  |
| `Guid`                             | Same as its text form.                                     |
| `byte[]`                           | Byte by byte.                                              |
| A type implementing `INmdbxKey<T>` | Byte by byte, as the type encodes itself.                  |

A type of your own can be a key: implement `INmdbxKey<TSelf>`, which encodes the value into the bytes of the map key
and decodes it back. Encode so the bytes order like the values, for example big-endian for numbers. A value type key
isn't boxed. Where it's serialized in the value, as an index member or with `StoreInValue`, it also needs a
MessagePack formatter, or `[MessagePackObject]`:

```csharp
public readonly record struct Sha256(ulong A, ulong B, ulong C, ulong D) : INmdbxKey<Sha256>
{
    public int EncodeKey(Span<byte> buffer)
    {
        BinaryPrimitives.WriteUInt64BigEndian(buffer, A);
        BinaryPrimitives.WriteUInt64BigEndian(buffer[8..], B);
        BinaryPrimitives.WriteUInt64BigEndian(buffer[16..], C);
        BinaryPrimitives.WriteUInt64BigEndian(buffer[24..], D);
        return 32;
    }

    public static Sha256 DecodeKey(ReadOnlySpan<byte> key) => new(
        BinaryPrimitives.ReadUInt64BigEndian(key), BinaryPrimitives.ReadUInt64BigEndian(key[8..]),
        BinaryPrimitives.ReadUInt64BigEndian(key[16..]), BinaryPrimitives.ReadUInt64BigEndian(key[24..]));
}
```

`Get`, `TryGet` and `All` set the primary key from the map key, so the key must be settable: a field that isn't
`readonly`, or a property with a `set` accessor, which can be private. A key MessagePack wouldn't serialize anyway,
such as a private field without `[Key]`, doesn't need `[IgnoreMember]`.

Some keys can't be set after the entity is created: a positional record parameter, an `init` property, or a field of a
`readonly` struct. Store those in the serialized value as well, with `StoreInValue = true`:

```csharp
[NmdbxEntity("tags")]
[MessagePackObject]
public partial record Tag([property: Key(0), NmdbxPrimaryKey(StoreInValue = true)] string Name, [property: Key(1)] int Uses);
```

To serialize with options other than `MessagePackSerializerOptions.Default`, pass them to `txn.Table<User>(options)`,
and use the same options every time you access that map.

### Auto-incremented keys

With `[NmdbxPrimaryKey(AutoIncrement = true)]` on an `int`, `uint`, `long` or `ulong` key, an entity inserted with the
key `0` gets the next number from the map's libmdbx sequence, starting at 1, and the number is set on the entity:

```csharp
[NmdbxEntity("orders")]
[MessagePackObject]
public partial class Order
{
    [IgnoreMember, NmdbxPrimaryKey(AutoIncrement = true)]
    public long Id { get; set; }

    [Key(0)]
    public string Code { get; set; } = "";
}

var order = new Order { Code = "A-1" };
orders.Insert(order);    // order.Id is 1, then 2 for the next one
```

- **Which writes assign a number:** `Insert`, `TryInsert` and `Upsert` assign one when the key is `0`. `Update` doesn't,
  so it can't find an entity with the key `0`. Because `0` marks an entity as new, don't use it as a real key.
- **Explicit keys:** an entity written with a key of its own keeps it. If the key is higher than the sequence, the
  sequence moves up to it, so later numbers can't collide with it. Negative keys are allowed and don't affect the
  sequence.
- **No gaps from failures:** the sequence moves only when the write succeeds. A failed insert, for example on a unique
  index, sets the key back to `0` and doesn't use up a number.
- **Transactions:** the sequence is committed and aborted with the transaction.
- **No reuse:** keys of erased entities aren't given again, even after `Clear`.
- **Requirements:** the entity must be a class, because a struct's copy wouldn't get the key, and the key must be
  settable.

### Entities with non-unique keys (multi-maps)

With `[NmdbxPrimaryKey(Unique = false)]`, any number of entities can share a key, like a multi-map: the map is created
with `DUPSORT`, and each entity is one value of its key. Use `txn.MultiTable<T>()` instead of `txn.Table<T>()`. The
compiler only lets each method take its own kind of entity.

```csharp
[NmdbxEntity("visits")]
[MessagePackObject]
public partial class Visit
{
    [IgnoreMember, NmdbxPrimaryKey(Unique = false)]
    public long UserId { get; set; }

    [Key(0)]
    public string Page { get; set; } = "";
}

var visits = txn.MultiTable<Visit>();
visits.Insert(new Visit { UserId = 1, Page = "home" });
visits.Insert(new Visit { UserId = 1, Page = "cart" });
foreach (var visit in visits.Find(1L)) { }   // both
visits.CountOf(1L);                          // 2
```

`EntityMultiTable<T>` has `Insert`, `TryInsert`, `Upsert`, `Replace`, `Get` and `TryGet` (the first entity of a key),
`Find` (all entities of a key), `CountOf`, `Contains` (by key or by entity), `Erase` (all entities of a key, or one
entity), `All`, `Count` and `Clear`. `Find` and `All` support `.Reusing()`.

- **What identifies an entity:** its key together with all of its serialized bytes. Storing the same entity twice
  under a key keeps one: `Insert` throws `KeyExistsException`, `TryInsert` returns `false`, and `Upsert` does nothing.
- **Changing an entity:** pass the stored one and its replacement to `Replace(old, replacement)`. The replacement may
  have another key. If the old entity isn't stored, `Replace` throws `NotFoundException`, and nothing changes if writing
  the replacement fails.
- **Order:** keys are ordered like in other tables. The entities of one key follow their serialized bytes, which isn't
  the order of any member.
- **Size limit:** each serialized entity is stored as a libmdbx multi-value, so it can't exceed the maximum key size,
  about 2 KB with the default 4 KB pages.
- **What multi-maps can't have:** secondary indexes and `AutoIncrement` keys. An index points to a key, and here a key
  doesn't identify a single entity.

### Compressed entities

With `[NmdbxEntity("…", Compressed = true)]`, the entities are stored compressed with
[LZ4](https://www.nuget.org/packages/LZ4.Managed), and read as usual:

```csharp
[NmdbxEntity("articles", Compressed = true)]
[MessagePackObject]
public partial class Article
{
    [IgnoreMember, NmdbxPrimaryKey(AutoIncrement = true)]
    public long Id { get; set; }

    [Key(0)]
    public string Title { get; set; } = "";

    [Key(1)]
    public string Body { get; set; } = "";
}
```

- **Dictionary:** an entity type gets an LZ4 dictionary once it has written 16,384 entities: every 4th one is a sample,
  cut to 4 KB, and the dictionary of up to 64 KB is trained from the 4,096 samples with FastCover, as zstd trains its
  dictionaries: the segments made of the strings most frequent in all of them. Small entities which share structure
  and text with the others, such as names and strings, compress much better with it. Before it exists, entities are
  compressed without one.
- **Where dictionaries are kept:** in the map `nmdbx.dictionaries`, in the same transaction as the first entity
  compressed with them, so they're committed and aborted with it. A dictionary's ID is made from its content, so a
  process uses one dictionary of an entity type for all the databases it opens, and each one gets a copy. Count that
  map in `MaxMaps`.
- **Nothing to lose:** an entity which compression doesn't make smaller, such as random bytes, is stored serialized, as
  without compression. A compressed value starts with a byte MessagePack never uses, so compression can be turned on or
  off for an existing map, and its entities are read either way.
- **Cost:** compression runs in the write transaction, and decompression in each read of an entity, into a pooled
  buffer. `TryGetStoredLength` gives the length an entity is stored as.
- **Not for multi-maps:** their values are ordered and told apart by their bytes.

### Secondary indexes

Mark a property or field with `[NmdbxIndex]` to look entities up by its value, or with `[NmdbxIndex(Unique = true)]` so
no two entities can share a value. `Insert`, `Upsert`, `Update`, `Erase` and `Clear` keep the indexes in sync in the
same transaction:

```csharp
[NmdbxEntity("people")]
[MessagePackObject]
public partial class Person
{
    [IgnoreMember, NmdbxPrimaryKey]
    public int Id { get; set; }

    [Key(0), NmdbxIndex(Unique = true)]
    public string? Email { get; set; }

    [Key(1), NmdbxIndex]
    public string City { get; set; } = "";

    [Key(2), NmdbxIndex]
    public int? Age { get; set; }
}

var people = txn.Table<Person>();
var ann = people.ByEmail.Get("ann@example.com");
foreach (var person in people.ByCity.Find("Paris")) { }    // in primary key order
foreach (var person in people.ByAge.Range(18, 30)) { }     // in age order, both bounds included
```

The generator gives the table of an entity one member per index, named `By` and the member name, such as `ByEmail`.
They're C# 14 extension properties, generated in a class next to the entity, so they're in scope wherever the entity
is. They use no expression trees or reflection, and encode lookup values with generated code. A project that sets
`<LangVersion>` below 14 gets extension methods instead: `people.ByEmail()`.

- **Accessibility:** a member is `public` for a public indexed member of a public entity, and `internal` otherwise. An
  entity that isn't accessible outside its containing type, such as a private nested class, gets no table members.
- **Other ways to get an index:** `people.Index(p => p.Email)` and `people.Index<long>("member")` also work, for
  example for an entity that gets no table members. They find the index by its member name when called. The lambda
  form builds an expression tree on every call, about 600 bytes, so prefer `ByEmail` or the name form in hot code.

An index has `Get`, `TryGet`, `Contains`, `Find`, `Range`, `All` and `Count`. A null bound leaves a `Range` open on that
side.

- **Value types:** an indexed value can be any primary key type, ordered the same way, or a nullable `int`, `uint`,
  `long`, `ulong`, `Guid` or `INmdbxKey<T>` value type. Null values, including null strings and arrays, aren't indexed, so several entities can
  have a null value in a unique index.
- **Collections:** a member that's a collection of such values, such as `List<string> Tags` or `long[] Scores`, is
  indexed by each distinct, non-null element. `articles.ByTags.Find("db")` returns every article tagged `db`, and
  `ByTags` is an `EntityIndex<Article, string>`. `Range` and `All` return an entity once per matching element, and
  `Count` counts elements. With `Unique = true`, no element can be in two entities. A write updates only the elements
  that changed. A `byte[]` stays a single binary value.
- **Unique conflicts:** writing an entity whose value another entity already has in a unique index throws
  `KeyExistsException`. The check runs before anything is written, so a failed write changes nothing.
- **Storage:** each index is a map of its own, named `"<entity map>.<member>"` unless you pass a name, as in
  `[NmdbxIndex("people.by_age")]`. It maps each value to the entity's primary key. A non-unique index stores the primary
  keys as multiple values per key, which limits a primary key to the maximum key size. Remember to count index maps in
  `MaxMaps`.
- **Adding an index:** when a write transaction opens a table whose index map doesn't exist yet, it builds the index from
  the existing entities. A read-only transaction can't build it, so it throws `InvalidOperationException` until a write
  transaction has opened the table once.
- **Removing an index:** this leaves its map behind. Drop the map with `txn.DropMap`, because if you add the index back
  later, it would find the old, outdated map.

For each entity, the generator adds a `partial` declaration that implements `INmdbxEntity<TEntity>`, or
`INmdbxMultiEntity<TEntity>` for a non-unique key. `txn.Table<T>()`
requires that interface, so passing a type that isn't an entity doesn't compile. The generator reports mapping
mistakes as compile errors:

| ID       | Error                                                                                   |
|----------|-----------------------------------------------------------------------------------------|
| NMDBX001 | The entity type, or a type it's nested in, isn't `partial`.                             |
| NMDBX002 | No member is marked with `[NmdbxPrimaryKey]`.                                           |
| NMDBX003 | More than one member is marked with `[NmdbxPrimaryKey]`, including in base classes.     |
| NMDBX004 | The primary key's type isn't one of the supported types listed above.                  |
| NMDBX005 | `StoreInValue = true`, but the primary key is marked with `[IgnoreMember]`.            |
| NMDBX006 | The primary key is static, has no getter, or is a private member of a base class.       |
| NMDBX007 | The entity type, or a type it's nested in, is generic.                                  |
| NMDBX008 | The map name is empty.                                                                  |
| NMDBX009 | The key can't be set: `init`, getter-only, or `readonly`. Use `StoreInValue = true`.    |
| NMDBX011 | An indexed member is static, has no getter, or is a private member of a base class.    |
| NMDBX012 | An indexed member's type isn't supported.                                               |
| NMDBX013 | The primary key is indexed.                                                             |
| NMDBX014 | An index map name is empty, or the same as the entity map or another index.            |
| NMDBX015 | Two indexed members get the same generated name, such as `Code` and `code` (`ByCode`).  |
| NMDBX016 | An auto-incremented key isn't an `int`, `uint`, `long` or `ulong`.                      |
| NMDBX017 | An auto-incremented key can't be set: `init`, getter-only, or `readonly`.               |
| NMDBX018 | An entity with an auto-incremented key is a struct.                                      |
| NMDBX019 | An entity with a non-unique key has an auto-incremented key.                             |
| NMDBX020 | An entity with a non-unique key has indexes.                                             |
| NMDBX021 | An entity with a non-unique key is `Compressed`.                                         |

Warning NMDBX010 means the key is stored as the map key, but MessagePack also serializes it: it's public or has
`[Key]`, and isn't marked `[IgnoreMember]`.

The primary key can be private, and can be declared in a base class. To use an entity map with the `Txn` API, open it
through `EntityTable<T>.Map`, encode keys with `EntityKeys.Encode`, and decode them with `EntityKeys.Decode*`.

## In-memory table for precomputed hashes

`NativeHashTable<TKey, TValue>` is a disposable class for fixed-width unmanaged keys and values.
The first native word of each key selects a bucket directly. Keys in the same bucket form a chain.
Equality compares all key bytes, including padding, so use keys with a stable byte representation.
Zero is a valid key.

Pass the bucket count to allocate a native buffer owned by the table. You can store the table in
a field and dispose it with the enclosing object.

```csharp
using nmdbx;

sealed class CertificateCache : IDisposable
{
    private readonly NativeHashTable<ulong, uint> ids = new(1_000_000);

    public bool TryAdd(ulong hash, uint id) => this.ids.TryAdd(hash, id);
    public bool TryGetId(ulong hash, out uint id) => this.ids.TryGetValue(hash, out id);
    public nuint RemoveOlderThan(uint cutoff) => this.ids.RemoveWhere(id => id < cutoff);
    public void Dispose() => this.ids.Dispose();
}
```

To supply existing storage, pass a `Memory<byte>` or a native pointer and a `nuint` byte length.
Both constructors initialize an empty table and borrow the buffer by default. Keep it available
exclusively to the table until disposal. For a buffer allocated by `NativeMemory.Alloc`, pass
`ownsBuffer: true` to transfer ownership and let the table call `NativeMemory.Free`.

All slots are usable. Even at capacity a miss searches only one chain, so the first word of the
hash should be well distributed. `TryAdd` returns false for a duplicate or a full table. `TryUpsert`
can replace an existing value even when full. Removed slots go on a free list for reuse.

For increasing IDs, `RemoveOlderThan` above keeps IDs at or above the cutoff and returns the
number of slots reclaimed. The caller chooses when to prune. `RemoveWhere` scans the table once
without storing any age information. For a large table, use `RemoveWhere(match, startBucket, bucketCount)`
to process a range of buckets at a time. Each range includes all entries chained to those buckets.

`GetByteCount(capacity)` includes the header, bucket heads and chain links. On 64-bit platforms the
header takes 16 bytes. The indexes use 8 bytes per slot through `uint.MaxValue` slots and 16 bytes
per slot above that threshold, regardless of the byte length of the buffer.

## Other .NET bindings for libmdbx

- [mdbx.NET](https://github.com/wangjia184/mdbx.NET): the oldest binding, published on NuGet as [`mdbx.NET`](https://www.nuget.org/packages/mdbx.NET); not updated since 2018.
- [Libmdbx.Net](https://github.com/igor-sidorovich/Libmdbx.Net)
- [libmdbx-dotnet](https://github.com/Mithril-mine/libmdbx-dotnet): P/Invoke bindings with a high-level API (documentation in Russian).

## License

[Apache License 2.0](LICENSE.txt), the same as libmdbx. The package includes libmdbx binaries; see [NOTICE.txt](NOTICE.txt) for its notice.
