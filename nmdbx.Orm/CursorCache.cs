namespace nmdbx.Orm;

/// <summary>
/// One unbound cursor per thread, which enumerations bind to their transaction and map instead of creating a cursor,
/// which allocates natively, for each enumeration.
/// </summary>
internal static class CursorCache
{
    [ThreadStatic]
    private static Cursor? cached;

    public static Cursor Rent(Txn txn, MapHandle map)
    {
        var cursor = cached;
        if (cursor is null)
        {
            return txn.OpenCursor(map);
        }

        // Taken while in use, so a nested enumeration creates its own.
        cached = null;
        try
        {
            cursor.Bind(txn, map);
            return cursor;
        }
        catch (MdbxException)
        {
            // E.g. a cursor of another environment: a new one reports the error, if there is one.
            cursor.Dispose();
            return txn.OpenCursor(map);
        }
    }

    public static void Return(Cursor cursor)
    {
        try
        {
            cursor.Unbind();
        }
        catch (MdbxException)
        {
            // E.g. its transaction ended before the enumeration.
            cursor.Dispose();
            return;
        }

        if (cached is null)
        {
            cached = cursor;
        }
        else
        {
            cursor.Dispose();
        }
    }
}
