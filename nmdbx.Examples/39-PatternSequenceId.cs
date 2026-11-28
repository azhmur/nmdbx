using System.Text;
using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// The pattern of issuing increasing identifiers: a counter stored in the database is incremented in the same
/// transaction as a record is inserted. Port of examples/c++/39-pattern-sequence-id.c++ from libmdbx.
/// </summary>
internal static class PatternSequenceId
{
    public static void Run()
    {
        using var env = EnvOpen(NewPath("39-pattern-sequence-id"));
        var ids = new StringBuilder();

        using (var txn = env.StartWrite())
        {
            var meta = txn.CreateMap("meta", KeyMode.Usual, ValueMode.Single);
            var users = txn.CreateMap("users", KeyMode.Usual, ValueMode.Single);

            foreach (var name in (string[])["alice", "bob", "carol"])
            {
                var id = NextId(txn, meta);
                txn.Upsert(users, name, Wrap(id));
                ids.Append(id).Append(' ');
            }

            txn.Commit();
        }

        Console.WriteLine($"ids: {ids}");
        Console.WriteLine("ok: sequence-id pattern works");
    }

    private static ulong NextId(Txn txn, MapHandle meta)
    {
        ulong current;

        try
        {
            current = txn.Get(meta, "seq").AsUInt64();
        }
        catch (NotFoundException)
        {
            current = 0;
        }

        txn.Upsert(meta, "seq", Wrap(++current));

        return current;
    }

    /// <summary>The bytes of the value in the native byte order, same as <c>mdbx::slice::wrap()</c>.</summary>
    private static byte[] Wrap(ulong value) => BitConverter.GetBytes(value);
}
