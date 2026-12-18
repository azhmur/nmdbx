using Microsoft.Win32.SafeHandles;

namespace nmdbx;

public sealed class EnvSafeHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public EnvSafeHandle() : base(true)
    {
    }

    public static readonly EnvSafeHandle Zero = new();

    protected override bool ReleaseHandle()
    {
        // Also when a forgotten environment is finalized.
        Env.ForgetSlowReaders(this.handle);
        return Native.mdbx_env_close_ex(this.handle, false) == MDBX_error.MDBX_SUCCESS;
    }
}
