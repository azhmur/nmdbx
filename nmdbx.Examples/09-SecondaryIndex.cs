using System.Text;
using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// A main table and a secondary index "role - list of IDs", updated in one transaction.
/// Port of examples/c++/09-secondary-index.c++ from libmdbx.
/// </summary>
internal static class SecondaryIndex
{
    public static void Run()
    {
        using var env = Open(NewPath("09-secondary-index"));

        using (var txn = env.StartWrite())
        {
            var users = txn.OpenDbi("users", MDBX_db_flags.MDBX_CREATE);

            // The index: the key is a role, the values are user IDs.
            var byRole = txn.OpenDbi("by_role", MDBX_db_flags.MDBX_CREATE | MDBX_db_flags.MDBX_DUPSORT);

            txn.Insert(users, "user1", "Alice|admin"u8);
            txn.Upsert(byRole, "admin", "user1"u8);
            txn.Insert(users, "user2", "Bob|dev"u8);
            txn.Upsert(byRole, "dev", "user2"u8);
            txn.Insert(users, "user3", "Carol|admin"u8);
            txn.Upsert(byRole, "admin", "user3"u8);

            txn.Commit();
        }

        // Deleting a user together with the record in the index.
        using (var txn = env.StartWrite())
        {
            var users = txn.OpenDbi("users");
            var byRole = txn.OpenDbi("by_role", MDBX_db_flags.MDBX_DUPSORT);

            txn.Delete(users, "user2");
            // Only the value of the given key.
            txn.Delete(byRole, "dev", "user2"u8);

            txn.Commit();
        }

        // The "all admins" query via the index.
        using var rtxn = env.StartRead();
        var index = rtxn.OpenDbi("by_role", MDBX_db_flags.MDBX_DUPSORT);
        using var cursor = rtxn.OpenCursor(index);
        var admins = new StringBuilder();

        for (var found = cursor.ToKeyExact("admin", out _, out var id);
             found;
             found = cursor.ToCurrentNextMulti(out _, out id))
        {
            admins.Append(Text(id)).Append(' ');
        }

        Console.WriteLine($"admins via index: {admins}");
        Console.WriteLine("ok: secondary index maintained in one txn");
    }
}
