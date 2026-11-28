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
        using var env = EnvOpen(NewPath("40-pattern-secondary-index"));

        using (var txn = env.StartWrite())
        {
            // The main table: id - name and role.
            var users = txn.CreateMap("users", KeyMode.Ordinal, ValueMode.Single);
            // The index: role - list of ids.
            var byRole = txn.CreateMap("by_role", KeyMode.Usual, ValueMode.Multi);

            (ulong Id, string Name, string Role)[] records =
                [(1, "alice", "admin"), (2, "bob", "dev"), (3, "carol", "admin")];

            foreach (var (id, name, role) in records)
            {
                txn.Upsert(users, id, Bytes($"{name}|{role}"));
                txn.Upsert(byRole, role, BitConverter.GetBytes(id));
            }

            txn.Commit();
        }

        using var rtxn = env.StartRead();
        var index = rtxn.OpenMap("by_role", KeyMode.Usual, ValueMode.Multi);
        using var cursor = rtxn.OpenCursor(index);
        var admins = new StringBuilder();

        for (var found = cursor.ToKeyExact("admin", out _, out var value);
             found;
             found = cursor.ToCurrentNextMulti(out _, out value))
        {
            admins.Append(value.AsUInt64()).Append(' ');
        }

        Console.WriteLine($"users with role=admin: {admins}");
        Console.WriteLine("ok: secondary-index pattern works");
    }
}
