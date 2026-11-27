using System.Text;
using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Safe deletion of values in a DUPSORT table with two cursors: one iterates, the other one deletes.
/// Port of examples/c++/06-dupsort-delete.c++ from libmdbx.
/// </summary>
internal static class DupsortDelete
{
    public static void Run()
    {
        using var env = Open(NewPath("06-dupsort-delete"));

        using (var txn = env.StartWrite())
        {
            var table = txn.OpenDbi("multi", MDBX_db_flags.MDBX_CREATE | MDBX_db_flags.MDBX_DUPSORT);

            foreach (var key in (string[])["alpha", "target", "omega"])
            {
                foreach (var value in (string[])["v1", "v2", "v3", "v4"])
                {
                    // Adds a value to the key.
                    txn.Upsert(table, key, Bytes(value));
                }
            }

            txn.Commit();
        }

        using var wtxn = env.StartWrite();
        var multi = wtxn.OpenDbi("multi", MDBX_db_flags.MDBX_DUPSORT);

        Dump(wtxn, multi, "values before delete (target):", "target");

        using (var iterator = wtxn.OpenCursor(multi))
        using (var remover = wtxn.OpenCursor(multi))
        {
            var deleted = 0;

            // The first value of the key is kept, and the rest are deleted.
            var found = iterator.ToKeyExact("target", out var key, out var value);

            if (found)
            {
                found = iterator.ToCurrentNextMulti(out key, out value);
            }

            for (; found; found = iterator.ToCurrentNextMulti(out key, out value))
            {
                if (remover.ToExactKeyValueEqual(key, value, out _, out _))
                {
                    // Deletes the current value only.
                    remover.Delete();
                    ++deleted;
                }
            }

            Console.WriteLine($"deleted {deleted} values of \"target\"");
        }

        Dump(wtxn, multi, "values after delete (target):", "target");
        wtxn.Commit();

        Console.WriteLine("ok: safe-delete with two cursors");
    }

    private static void Dump(Txn txn, uint table, string label, string searchKey)
    {
        var line = new StringBuilder(label);
        using var cursor = txn.OpenCursor(table);

        for (var found = cursor.ToKeyExact(searchKey, out _, out var value);
             found;
             found = cursor.ToCurrentNextMulti(out _, out value))
        {
            line.Append(Text(value)).Append(' ');
        }

        Console.WriteLine(line);
    }
}
