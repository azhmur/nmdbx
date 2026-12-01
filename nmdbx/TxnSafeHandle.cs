using Microsoft.Win32.SafeHandles;

namespace libmdbx;

public sealed class TxnSafeHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public TxnSafeHandle() : base(true)
    {
    }

    public static readonly TxnSafeHandle Zero = new();

    /// <summary>
    /// Points the handle to another native transaction, when libmdbx replaces the transaction in place,
    /// e.g. by <c>mdbx_txn_commit_embark_read()</c> or <c>mdbx_txn_amend()</c>.
    /// </summary>
    internal void Rebind(nint txn)
    {
        if (txn == 0)
        {
            this.SetHandleAsInvalid();
        }
        else
        {
            this.SetHandle(txn);
        }
    }

    protected override bool ReleaseHandle()
    {
        return Native.mdbx_txn_abort(this.handle) == MDBX_error.MDBX_SUCCESS;
    }
}
