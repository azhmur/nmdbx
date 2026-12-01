using System.Runtime.InteropServices;

namespace libmdbx;

/// <summary>
/// The four integer markers (aka "canary") associated with the environment, same as <c>MDBX_canary</c>.
/// </summary>
/// <remarks>
/// <c>x</c>, <c>y</c> and <c>z</c> are set by <see cref="Txn.PutCanary"/>, while <c>v</c> is always set to the number of
/// the transaction which changed them. Changes become visible outside the transaction once it is committed.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public record struct MDBX_canary(ulong x, ulong y, ulong z, ulong v);

/// <summary>The state of a map handle in a transaction, same as <c>MDBX_dbi_state_t</c>.</summary>
[Flags]
public enum MDBX_dbi_state : uint
{
    /// <summary>The map was written in this transaction.</summary>
    MDBX_DBI_DIRTY = 0x01,

    /// <summary>The cached record of the named map is older than the transaction.</summary>
    MDBX_DBI_STALE = 0x02,

    /// <summary>The handle of the named map was opened in this transaction.</summary>
    MDBX_DBI_FRESH = 0x04,

    /// <summary>The handle of the named map was created in this transaction.</summary>
    MDBX_DBI_CREAT = 0x08,
}
