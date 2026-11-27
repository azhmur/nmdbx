using System.Buffers.Binary;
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
        using var env = Open(NewPath("39-pattern-sequence-id"));
        var ids = new StringBuilder();

        using (var txn = env.StartWrite())
        {
            var meta = txn.OpenDbi("meta", MDBX_db_flags.MDBX_CREATE);
            var users = txn.OpenDbi("users", MDBX_db_flags.MDBX_CREATE);

            foreach (var name in (string[])["alice", "bob", "carol"])
            {
                var id = NextId(txn, meta);
                txn.Upsert(users, name, Pack(id));
                ids.Append(id).Append(' ');
            }

            txn.Commit();
        }

        Console.WriteLine($"ids: {ids}");
        Console.WriteLine("ok: sequence-id pattern works");
    }

    private static ulong NextId(Txn txn, uint meta)
    {
        var current = txn.TryGet(meta, "seq", out var value) ? BinaryPrimitives.ReadUInt64LittleEndian(value) : 0;

        txn.Upsert(meta, "seq", Pack(++current));

        return current;
    }

    private static byte[] Pack(ulong value)
    {
        var bytes = new byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64LittleEndian(bytes, value);
        return bytes;
    }
}
