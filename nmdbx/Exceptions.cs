using System.Runtime.InteropServices;

namespace libmdbx;

internal static class Exceptions
{
#if NET9_0_OR_GREATER
    private static readonly Lock strErrorLock = new();
#else
    private static readonly object strErrorLock = new();
#endif

    // The system error codes, which differ between the platforms.
    internal static readonly MDBX_error ENODATA = (MDBX_error)(OperatingSystem.IsWindows() ? 38 : 61);
    private static readonly MDBX_error EPERM = (MDBX_error)1;
    private static readonly MDBX_error EACCESS = (MDBX_error)(OperatingSystem.IsWindows() ? 5 : 13);
    private static readonly MDBX_error EREMOTE = (MDBX_error)(OperatingSystem.IsWindows() ? 4352 : 121);

    public static void ThrowOnError(MDBX_error error)
    {
        if (error != MDBX_error.MDBX_SUCCESS)
        {
            throw Create(error);
        }
    }

    public static void ValidateSpanWriteFlags(MDBX_put_flags flags)
    {
        var unsupported = flags & (MDBX_put_flags.MDBX_RESERVE | MDBX_put_flags.MDBX_MULTIPLE);
        if (unsupported != 0)
        {
            throw new ArgumentException($"A span-based write cannot use {unsupported}.", nameof(flags));
        }
    }

    public static MdbxException Create(MDBX_error error)
    {
        string message;

        lock (strErrorLock)
        {
            var ptr = Native.mdbx_strerror(error);

            message = Marshal.PtrToStringAnsi(ptr) ?? $"libmdbx error {error}";
        }

        return Create(error, message);
    }

    /// <summary>Creates the exception of the same class as the C++ API of libmdbx throws for the error.</summary>
    internal static MdbxException Create(MDBX_error error, string message)
    {
        switch (error)
        {
            case MDBX_error.MDBX_BAD_DBI: return new BadMapIdException(error, message);
            case MDBX_error.MDBX_BAD_TXN: return new BadTransactionException(error, message);
            case MDBX_error.MDBX_BAD_VALSIZE: return new BadValueSizeException(error, message);
            case MDBX_error.MDBX_CORRUPTED:
            case MDBX_error.MDBX_CURSOR_FULL:
            case MDBX_error.MDBX_PAGE_NOTFOUND: return new DbCorruptedException(error, message);
            case MDBX_error.MDBX_MAP_FULL: return new DbFullException(error, message);
            case MDBX_error.MDBX_INVALID: return new DbInvalidException(error, message);
            case MDBX_error.MDBX_TOO_LARGE: return new DbTooLargeException(error, message);
            case MDBX_error.MDBX_UNABLE_EXTEND_MAPSIZE: return new DbUnableExtendException(error, message);
            case MDBX_error.MDBX_VERSION_MISMATCH: return new DbVersionMismatchException(error, message);
            case MDBX_error.MDBX_WANNA_RECOVERY: return new DbWannaWriteForRecoveryException(error, message);
            case MDBX_error.MDBX_EBADSIGN:
            case MDBX_error.MDBX_PANIC: return new FatalException(error, message);
            case MDBX_error.MDBX_INCOMPATIBLE: return new IncompatibleOperationException(error, message);
            case MDBX_error.MDBX_PAGE_FULL: return new InternalPageFullException(error, message);
            case MDBX_error.MDBX_PROBLEM: return new InternalProblemException(error, message);
            case MDBX_error.MDBX_KEYEXIST: return new KeyExistsException(error, message);
            case MDBX_error.MDBX_EKEYMISMATCH: return new KeyMismatchException(error, message);
            case MDBX_error.MDBX_DBS_FULL: return new MaxMapsReachedException(error, message);
            case MDBX_error.MDBX_READERS_FULL: return new MaxReadersReachedException(error, message);
            case MDBX_error.MDBX_EMULTIVAL: return new MultivalueException(error, message);
            case MDBX_error.MDBX_NOTFOUND: return new NotFoundException(error, message);
            case MDBX_error.MDBX_BAD_RSLOT: return new ReaderSlotBusyException(error, message);
            case MDBX_error.MDBX_BUSY: return new SomethingBusyException(error, message);
            case MDBX_error.MDBX_THREAD_MISMATCH: return new ThreadMismatchException(error, message);
            case MDBX_error.MDBX_TXN_FULL: return new TransactionFullException(error, message);
            case MDBX_error.MDBX_TXN_OVERLAPPING: return new TransactionOverlappingException(error, message);
            case MDBX_error.MDBX_DUPLICATED_LCK: return new DuplicatedLckFileException(error, message);
            case MDBX_error.MDBX_DANGLING_DBI: return new DanglingMapIdException(error, message);
            case MDBX_error.MDBX_OUSTED: return new TransactionOustedException(error, message);
            case MDBX_error.MDBX_MVCC_RETARDED: return new MvccRetardedException(error, message);
            case MDBX_error.MDBX_LAGGARD_READER: return new LaggardReaderException(error, message);
        }

        if (error == ENODATA)
        {
            return new NoDataException(error, message);
        }

        if (error == EPERM)
        {
            return new OperationNotPermittedException(error, message);
        }

        if (error == EACCESS)
        {
            return new PermissionDeniedOrNotWriteableException(error, message);
        }

        if (error == EREMOTE)
        {
            return new RemoteMediaException(error, message);
        }

        return new MdbxException(error, message);
    }
}
