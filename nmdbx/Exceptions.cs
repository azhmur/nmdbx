using System.Runtime.InteropServices;

namespace libmdbx;

internal static class Exceptions
{
    private static readonly Lock strErrorLock = new();

    public static void ThrowOnError(MDBX_error error)
    {
        if (error != MDBX_error.MDBX_SUCCESS)
        {
            string message;

            lock (strErrorLock)
            {
                var ptr = Native.mdbx_strerror(error);

                message = Marshal.PtrToStringAnsi(ptr) ?? $"libmdbx error {error}";
            }

            throw new ApplicationException(message);
        }
    }
}
