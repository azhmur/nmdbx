using System.Buffers.Binary;
using System.Text;
using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// The pattern of a secondary index "field value - list of IDs" over a DUPSORT table, updated in the same
/// transaction as the main one. Port of examples/c++/40-pattern-secondary-index.c++ from libmdbx.
/// </summary>
internal static class PatternSecondaryIndex
{
    public static void Run()
    {
        using var env = Open(NewPath("40-pattern-secondary-index"));

        using (var txn = env.StartWrite())
        {
            // The main table: id - name and role.
            var users = txn.OpenDbi("users", MDBX_db_flags.MDBX_CREATE | MDBX_db_flags.MDBX_INTEGERKEY);
            // The index: role - list of ids.
            var byRole = txn.OpenDbi("by_role", MDBX_db_flags.MDBX_CREATE | MDBX_db_flags.MDBX_DUPSORT);

            (ulong Id, string Name, string Role)[] records =
                [(1, "alice", "admin"), (2, "bob", "dev"), (3, "carol", "admin")];

            foreach (var (id, name, role) in records)
            {
                var packed = new byte[sizeof(ulong)];
                BinaryPrimitives.WriteUInt64LittleEndian(packed, id);

                txn.Upsert(users, id, Bytes($"{name}|{role}"));
                txn.Upsert(byRole, role, packed);
            }

            txn.Commit();
        }

        using var rtxn = env.StartRead();
        var index = rtxn.OpenDbi("by_role", MDBX_db_flags.MDBX_DUPSORT);
        using var cursor = rtxn.OpenCursor(index);
        var admins = new StringBuilder();

        for (var found = cursor.ToKeyExact("admin", out _, out var value);
             found;
             found = cursor.ToCurrentNextMulti(out _, out value))
        {
            admins.Append(BinaryPrimitives.ReadUInt64LittleEndian(value)).Append(' ');
        }

        Console.WriteLine($"users with role=admin: {admins}");
        Console.WriteLine("ok: secondary-index pattern works");
    }
}
