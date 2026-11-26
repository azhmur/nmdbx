using Microsoft.Win32.SafeHandles;

namespace libmdbx;

public sealed class CursorSafeHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public CursorSafeHandle() : base(true)
    {
    }

    protected override bool ReleaseHandle()
    {
        return Native.mdbx_cursor_close2(this.handle) == MDBX_error.MDBX_SUCCESS;
    }
}
