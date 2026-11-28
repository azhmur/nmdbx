using System.Text;

namespace libmdbx.Tests;

/// <summary>An environment in its own temporary directory, so tests can run in parallel.</summary>
internal sealed class TestDatabase : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("nmdbx-tests-");

    public TestDatabase(MDBX_env_flags flags = MDBX_env_flags.MDBX_ENV_DEFAULTS, Action<Env>? configure = null)
    {
        this.Env.SetExtraOption(ExtraRuntimeOption.MaxMaps, 16);
        configure?.Invoke(this.Env);
        this.Env.Open(this.Path, MDBX_env_flags.MDBX_NOSUBDIR | flags, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    public Env Env { get; } = new();

    public string Path => System.IO.Path.Combine(this.directory.FullName, "data.mdbx");

    public Txn Write() => new(this.Env, MDBX_txn_flags.MDBX_TXN_READWRITE);

    public Txn Read() => new(this.Env, MDBX_txn_flags.MDBX_TXN_RDONLY);

    /// <summary>Creates a table with the given keys, each having the value "v" + key.</summary>
    public MapHandle CreateTable(params string[] keys)
    {
        using var txn = this.Write();
        var dbi = txn.OpenMap("table", MDBX_db_flags.MDBX_CREATE);

        foreach (var key in keys)
        {
            txn.Put(dbi, Bytes(key), Bytes("v" + key));
        }

        txn.Commit();
        return dbi;
    }

    public static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    public static string Text(ReadOnlySpan<byte> bytes) => Encoding.UTF8.GetString(bytes);

    public void Dispose()
    {
        this.Env.Dispose();
        this.directory.Delete(recursive: true);
    }
}
