using System.Runtime.InteropServices;

namespace libmdbx;

/// <summary>Lightweight transparent cache entry used by <see cref="Txn.GetCached(MapHandle, ReadOnlySpan{byte}, ref MDBX_cache_entry, bool)"/> and <see cref="Txn.TryGetCached(MapHandle, ReadOnlySpan{byte}, ref MDBX_cache_entry, out ReadOnlySpan{byte}, out MDBX_cache_status, bool)"/>.</summary>
/// <remarks>
/// The entry preserves the location of a value retrieved from the database, along with the IDs of transactions
/// which allow checking quickly whether the value has changed since. Each entry corresponds to a single key.
/// <para>
/// The <c>default</c> value is an initialized entry, the same as after <c>mdbx_cache_init()</c>.
/// </para>
/// <para>
/// An entry shared by multiple threads must stay at the same location, e.g. a field of a class or an array element.
/// </para>
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public struct MDBX_cache_entry
{
    /* The transaction/MVCC-snapshot ID of a page or other internal DB structure that hold the cached data or reflect it state. */
    public ulong trunk_txnid;

    /* The recent transaction/MVCC-snapshot ID wherein the cache entry was checked and confirmed. */
    public ulong last_confirmed_txnid;

    /* The offset of cached data value for a corresponding key. The zero value means MDBX_NOTFOUND. */
    public nuint offset;

    /* The length of cached data value for a corresponding key. */
    public uint length;
}
