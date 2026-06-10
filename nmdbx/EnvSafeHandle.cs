using Microsoft.Win32.SafeHandles;

namespace libmdbx;

public sealed class EnvSafeHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public EnvSafeHandle() : base(true)
    {
    }

    public static readonly EnvSafeHandle Zero = new();

    protected override bool ReleaseHandle()
    {
        return Native.mdbx_env_close_ex(this.handle, false) == MDBX_error.MDBX_SUCCESS;
    }
}
