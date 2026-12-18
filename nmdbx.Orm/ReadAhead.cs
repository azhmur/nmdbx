namespace nmdbx.Orm;

/// <summary>
/// One buffer per thread for the records which enumerations in read-only transactions read ahead with
/// <see cref="Cursor.GetBatch"/>, so an enumeration allocates no buffer of its own.
/// </summary>
internal static class ReadAhead
{
    /// <summary>The records one call reads, enough to make the cost of the call per record small.</summary>
    public const int Records = 64;

    [ThreadStatic]
    private static MDBX_val[]? cached;

    public static MDBX_val[] Rent()
    {
        // Taken while in use, so a nested enumeration gets its own.
        var buffer = cached ?? new MDBX_val[2 * Records];
        cached = null;
        return buffer;
    }

    public static void Return(MDBX_val[] buffer) => cached ??= buffer;
}
