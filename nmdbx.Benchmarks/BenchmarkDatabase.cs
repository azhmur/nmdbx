using System.Text;
using nmdbx.Orm;

namespace nmdbx.Benchmarks;

/// <summary>
/// An environment in a temporary directory, filled with the same data for every benchmark: a map with UTF-8 keys, a
/// map with integer keys, and entities with and without indexes.
/// </summary>
internal sealed class BenchmarkDatabase : IDisposable
{
    /// <summary>The number of records in each map, a power of two so keys can be cycled with a mask.</summary>
    public const int Count = 1 << 16;

    public const int ValueSize = 100;

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("nmdbx-benchmarks-");

    public BenchmarkDatabase()
    {
        // Hides the notices libmdbx prints to stderr while creating and filling the database.
        Native.mdbx_setup_debug(MDBX_log_level.MDBX_LOG_WARN, MDBX_debug_flags.MDBX_DBG_DONTCHANGE,
            Native.MDBX_LOGGER_DONTCHANGE);

        this.Env.SetExtraOption(ExtraRuntimeOption.MaxMaps, 16);
        this.Env.SetGeometry(new Geometry().MakeDynamic(Geometry.MB, 1024 * Geometry.MB));
        this.Env.Open(Path.Combine(this.directory.FullName, "data.mdbx"), MDBX_env_flags.MDBX_NOSUBDIR,
            UnixFileMode.UserRead | UnixFileMode.UserWrite);

        var value = new byte[ValueSize];
        Random.Shared.NextBytes(value);

        using var txn = this.Write();
        this.BytesMap = txn.CreateMap("bytes");
        this.IntegerMap = txn.CreateMap("integers", KeyMode.Ordinal);

        var items = txn.Table<Item>();
        var people = txn.Table<Person>();
        for (var i = 0; i < Count; i++)
        {
            txn.Put(this.BytesMap, StringKey(i), value);
            txn.Put(this.IntegerMap, IntegerKey(i), value);
            items.Insert(NewItem(i));
            people.Insert(NewPerson(i));
        }

        txn.Commit();
    }

    public Env Env { get; } = new();

    public MapHandle BytesMap { get; }

    public MapHandle IntegerMap { get; }

    public Txn Write() => new(this.Env, MDBX_txn_flags.MDBX_TXN_READWRITE);

    public Txn Read() => new(this.Env, MDBX_txn_flags.MDBX_TXN_RDONLY);

    public static string StringKey(int i) => $"key-{i:D8}";

    public static ulong IntegerKey(int i) => (ulong)i * 7919;

    public static Item NewItem(int i) => new() { Id = i, Name = $"item {i}", Value = i };

    public static Person NewPerson(int i) => new()
    {
        Id = i,
        Email = $"person{i}@example.com",
        City = $"city {i % 100}",
        Age = 20 + (i % 50),
    };

    /// <summary>The numbers 0 to <see cref="Count"/> - 1 in a random but repeatable order.</summary>
    public static int[] ShuffledIndexes()
    {
        var indexes = Enumerable.Range(0, Count).ToArray();
        new Random(42).Shuffle(indexes);
        return indexes;
    }

    public static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    public void Dispose()
    {
        this.Env.Dispose();
        this.directory.Delete(recursive: true);
    }
}
