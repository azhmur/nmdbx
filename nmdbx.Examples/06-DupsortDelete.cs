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
        using var env = EnvOpen(NewPath("06-dupsort-delete"));

        using (var txn = env.StartWrite())
        {
            var table = txn.CreateMap("multi", KeyMode.Usual, ValueMode.Multi);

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
        var multi = wtxn.OpenMap("multi", KeyMode.Usual, ValueMode.Multi);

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
                remover.ToExactKeyValueEqual(key, value, out _, out _);

                // Deletes the current value only.
                if (remover.Erase(false))
                {
                    ++deleted;
                }
            }

            Console.WriteLine($"deleted {deleted} values of \"target\"");
        }

        Dump(wtxn, multi, "values after delete (target):", "target");
        wtxn.Commit();

        Console.WriteLine("ok: safe-delete with two cursors");
    }

    private static void Dump(Txn txn, MapHandle table, string label, string searchKey)
    {
        var line = new StringBuilder(label);
        using var cursor = txn.OpenCursor(table);

        for (var found = cursor.ToKeyExact(searchKey, out _, out var value);
             found;
             found = cursor.ToCurrentNextMulti(out _, out value))
        {
            line.Append(value.AsString()).Append(' ');
        }

        Console.WriteLine(line);
    }
}
