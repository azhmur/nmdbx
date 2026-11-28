using System.Text;
using static libmdbx.Examples.Example;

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
        using var env = EnvOpen(NewPath("05-cursors"));

        using (var txn = env.StartWrite())
        {
            // Without a name the main (unnamed) table is opened.
            var table = txn.OpenMap();

            for (var i = 0; i < 10; ++i)
            {
                txn.Insert(table, $"k{i}", Bytes($"v{i}"));
            }

            txn.Commit();
        }

        using var rtxn = env.StartRead();
        var rtable = rtxn.OpenMap();
        using var cursor = rtxn.OpenCursor(rtable);

        // Forward iteration: FIRST then NEXT until the end.
        var forwardCount = 0;
        var forward = new StringBuilder();

        for (var found = cursor.ToFirst(out var key, out _);
             found;
             found = cursor.ToNext(out key, out _))
        {
            forward.Append(key.AsString()).Append(' ');
            ++forwardCount;
        }

        Console.WriteLine($"forward ({forwardCount}): {forward}");

        // SET_RANGE: the first key not less than the given one.
        SetRange(cursor, "k5");
        SetRange(cursor, "k5x");

        // Backward iteration: LAST then PREV until the beginning.
        var backwardCount = 0;
        var backward = new StringBuilder();

        for (var found = cursor.ToLast(out var key, out _);
             found;
             found = cursor.ToPrevious(out key, out _))
        {
            backward.Append(key.AsString()).Append(' ');
            ++backwardCount;
        }

        Console.WriteLine($"backward ({backwardCount}): {backward}");

        Console.WriteLine("ok: FIRST/NEXT, SET_RANGE, LAST/PREV iterated");
    }

    private static void SetRange(Cursor cursor, string searchKey)
    {
        var result = cursor.ToKeyGreaterOrEqual(searchKey, out var key, out _)
            ? key.AsString()
            : "<none>";

        Console.WriteLine($"set_range({searchKey}) -> {result}");
    }
}
