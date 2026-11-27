using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Handling of the expected error codes, and a retry pattern for a busy environment.
/// Port of examples/c++/17-error-handling.c++ from libmdbx.
/// </summary>
internal static class ErrorHandling
{
    public static void Run()
    {
        var path = NewPath("17-error-handling");
        using var env = Open(path);

        using (var txn = env.StartWrite())
        {
            var table = txn.OpenDbi();

            // MDBX_KEYEXIST is expected when inserting an existing key.
            txn.Insert(table, "key", "v1"u8);
            Report("key_exists", Expect(MDBX_error.MDBX_KEYEXIST, () => txn.Insert(table, "key", "v2"u8)));

            // MDBX_NOTFOUND is expected when reading a missing key.
            Report("not_found", Expect(MDBX_error.MDBX_NOTFOUND, () => _ = txn.Get(table, "absent").Length));

            txn.Commit();
        }

        // Opening the environment exclusively while it is already open fails as busy.
        // Such a failure is handled by retrying a limited number of times.
        const int maxAttempts = 3;
        var attempt = 0;

        for (; attempt < maxAttempts; ++attempt)
        {
            try
            {
                using var busy = Open(path, Env.DefaultOpenFlags | MDBX_env_flags.MDBX_EXCLUSIVE);
                Check(false, "exclusive open unexpectedly succeeded");
            }
            catch (MdbxException ex)
            {
                Console.WriteLine($"busy attempt {attempt + 1}: failed ({ex.Message})");
            }
        }

        Console.WriteLine($"busy: persists after {attempt} attempts (expected while env is open)");
        Console.WriteLine("ok: expected codes parsed, retry pattern shown");
    }

    private static void Report(string label, MdbxException ex)
        => Console.WriteLine($"{label}: code={(int)ex.Error} ({ex.Message})");
}
