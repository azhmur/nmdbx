using Microsoft.Win32.SafeHandles;

namespace libmdbx;

public sealed class TxnSafeHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public TxnSafeHandle() : base(true)
    {
    }

    public static readonly TxnSafeHandle Zero = new();

    protected override bool ReleaseHandle()
    {
        return Native.mdbx_txn_abort(this.handle) == MDBX_error.MDBX_SUCCESS;
    }
}
