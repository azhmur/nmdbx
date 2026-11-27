using System.Text;

namespace libmdbx.Examples;

/// <summary>
/// Cursors: forward iteration (FIRST/NEXT) and backward (LAST/PREV),
/// the "nearest greater-or-equal key" search (SET_RANGE).
/// Port of examples/c++/05-cursors.c++ from libmdbx.
/// </summary>
/// <remarks>
/// Expected output:
/// <code>
/// forward (10): k0 k1 k2 k3 k4 k5 k6 k7 k8 k9
/// set_range(k5) -> k5
/// set_range(k5x) -> k6
/// backward (10): k9 k8 k7 k6 k5 k4 k3 k2 k1 k0
/// ok: FIRST/NEXT, SET_RANGE, LAST/PREV iterated
/// </code>
/// </remarks>
internal static class Cursors
{
    public static void Run()
    {
        var path = Path.Combine(Path.GetTempPath(), "mdbx-05-cursors.mdbx");

        // Env.Delete throws if there is nothing to delete.
        if (File.Exists(path))
        {
            Env.Delete(path, MDBX_env_delete_mode.MDBX_ENV_JUST_DELETE);
        }

        using var env = new Env();
        env.Open(path);

        using (var txn = env.StartWrite())
        {
            // Without a name the main (unnamed) table is opened.
            var table = txn.OpenDbi();

            for (var i = 0; i < 10; ++i)
            {
                txn.Insert(table, $"k{i}", Encoding.UTF8.GetBytes($"v{i}"));
            }

            txn.Commit();
        }

        using var rtxn = env.StartRead();
        var rtable = rtxn.OpenDbi();
        using var cursor = rtxn.OpenCursor(rtable);

        // Forward iteration: FIRST then NEXT until the end.
        var forwardCount = 0;
        var forward = new StringBuilder();

        for (var found = cursor.MoveFirst(out var key, out _);
             found;
             found = cursor.MoveNext(out key, out _))
        {
            forward.Append(Text(key)).Append(' ');
            ++forwardCount;
        }

        Console.WriteLine($"forward ({forwardCount}): {forward}");

        // SET_RANGE: the first key not less than the given one.
        SetRange(cursor, "k5");
        SetRange(cursor, "k5x");

        // Backward iteration: LAST then PREV until the beginning.
        var backwardCount = 0;
        var backward = new StringBuilder();

        for (var found = cursor.MoveLast(out var key, out _);
             found;
             found = cursor.MovePrevious(out key, out _))
        {
            backward.Append(Text(key)).Append(' ');
            ++backwardCount;
        }

        Console.WriteLine($"backward ({backwardCount}): {backward}");

        Console.WriteLine("ok: FIRST/NEXT, SET_RANGE, LAST/PREV iterated");
    }

    private static void SetRange(Cursor cursor, string searchKey)
    {
        var result = cursor.ToKeyGreaterOrEqual(searchKey, out var key, out _)
            ? Text(key)
            : "<none>";

        Console.WriteLine($"set_range({searchKey}) -> {result}");
    }

    private static string Text(ReadOnlySpan<byte> bytes) => Encoding.UTF8.GetString(bytes);
}
