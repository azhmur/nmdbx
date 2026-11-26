using libmdbx;
using System.Diagnostics;
using System.Text;

uint dbi = 0;

Native.mdbx_setup_debug(MDBX_log_level.MDBX_LOG_WARN, MDBX_debug_flags.MDBX_DBG_DONTCHANGE, Native.MDBX_LOGGER_DONTCHANGE);

/*try 
{ 
    Env.Delete("data", MDBX_env_delete_mode.MDBX_ENV_JUST_DELETE);
}
catch (Exception ex)
{
    Console.WriteLine("Failed to delete existing environment: " + ex.Message);
}*/

using (var env = new Env())
{
    env.SetOption(MDBX_option.MDBX_opt_max_db, 100);

    env.Open("data", MDBX_env_flags.MDBX_SAFE_NOSYNC, UnixFileMode.UserWrite | UnixFileMode.UserRead);

    using (var txn = new Txn(env, MDBX_txn_flags.MDBX_TXN_READWRITE))
    {
        var dbiName = "test" + Random.Shared.NextInt64();
        dbi = txn.OpenDbi(dbiName, MDBX_db_flags.MDBX_CREATE);

        Console.WriteLine($"{dbi}={dbiName}");

        txn.EnumerateTables((ctx, txn, in name, flags, in stat, dbi) => { Console.WriteLine(Encoding.UTF8.GetString(name.AsSpan())); return 0; }, 0);

        txn.Commit();
    }



    var watch = Stopwatch.StartNew();
    for (int i = 0; i < 100000; ++i)
    {
        using var txn = new Txn(env, MDBX_txn_flags.MDBX_TXN_READWRITE);

        for (int j = 0; j < 10; ++j)
        {
            var text = Encoding.UTF8.GetBytes(i.ToString() + "_" + j);

            txn.Put(dbi, text, text);
        }

        txn.Commit();

        if (watch.ElapsedMilliseconds >= 1000)
        {
            Console.WriteLine($"Inserted {i} in {watch.ElapsedMilliseconds} ms");
            watch.Restart();
        }
    }

    //Console.WriteLine(env.GetStats());
    //Console.WriteLine(env.GetInfo());
    Console.WriteLine("CPU Time: " + Process.GetCurrentProcess().TotalProcessorTime);

    watch.Restart();
    for (int i = 0; i < 100000; ++i)
    {
        using var txn = new Txn(env, MDBX_txn_flags.MDBX_TXN_RDONLY);

        var text = Encoding.UTF8.GetBytes(i.ToString());

        txn.TryGet(dbi, text, out _);

        if (watch.ElapsedMilliseconds >= 1000)
        {
            Console.WriteLine($"Get {i} in {watch.ElapsedMilliseconds} ms");
            watch.Restart();
        }
    }

    Console.WriteLine($"Get 100000 in {watch.ElapsedMilliseconds} ms");
}

