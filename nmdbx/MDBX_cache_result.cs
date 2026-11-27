using System.Runtime.InteropServices;

namespace libmdbx;

/// <summary>Pair of error code and cache status as a result of <c>mdbx_cache_get()</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct MDBX_cache_result
{
    /** The error code of getting data same as from mdbx_get(). */
    public MDBX_error errcode;

    /** The result of cache operation. */
    public MDBX_cache_status status;
}
