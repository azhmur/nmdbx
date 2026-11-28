namespace libmdbx;

/// <summary>
/// An error returned by libmdbx. The errors which have a dedicated exception class in the C++ API are thrown
/// as the corresponding subclasses, e.g. <see cref="KeyExistsException"/> for <see cref="MDBX_error.MDBX_KEYEXIST"/>.
/// </summary>
public class MdbxException(MDBX_error error, string message) : ApplicationException(message)
{
    /// <summary>The error code returned by libmdbx.</summary>
    public MDBX_error Error { get; } = error;
}

// The subclasses below have the same names as the exceptions of the C++ API of libmdbx (mdbx::key_exists etc.).

/// <summary><see cref="MDBX_error.MDBX_BAD_DBI"/>.</summary>
public class BadMapIdException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_BAD_TXN"/>.</summary>
public class BadTransactionException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_BAD_VALSIZE"/>.</summary>
public class BadValueSizeException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary>
/// <see cref="MDBX_error.MDBX_CORRUPTED"/>, <see cref="MDBX_error.MDBX_CURSOR_FULL"/> or
/// <see cref="MDBX_error.MDBX_PAGE_NOTFOUND"/>.
/// </summary>
public class DbCorruptedException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_MAP_FULL"/>.</summary>
public class DbFullException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_INVALID"/>.</summary>
public class DbInvalidException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_TOO_LARGE"/>.</summary>
public class DbTooLargeException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_UNABLE_EXTEND_MAPSIZE"/>.</summary>
public class DbUnableExtendException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_VERSION_MISMATCH"/>.</summary>
public class DbVersionMismatchException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_WANNA_RECOVERY"/>.</summary>
public class DbWannaWriteForRecoveryException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_EBADSIGN"/> or <see cref="MDBX_error.MDBX_PANIC"/>.</summary>
public class FatalException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_INCOMPATIBLE"/>.</summary>
public class IncompatibleOperationException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_PAGE_FULL"/>.</summary>
public class InternalPageFullException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_PROBLEM"/>.</summary>
public class InternalProblemException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_KEYEXIST"/>.</summary>
public class KeyExistsException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_EKEYMISMATCH"/>.</summary>
public class KeyMismatchException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_DBS_FULL"/>.</summary>
public class MaxMapsReachedException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_READERS_FULL"/>.</summary>
public class MaxReadersReachedException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_EMULTIVAL"/>.</summary>
public class MultivalueException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><c>MDBX_ENODATA</c>, a system error code.</summary>
public class NoDataException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_NOTFOUND"/>.</summary>
public class NotFoundException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><c>MDBX_EPERM</c>, a system error code.</summary>
public class OperationNotPermittedException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><c>MDBX_EACCESS</c>, a system error code.</summary>
public class PermissionDeniedOrNotWriteableException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_BAD_RSLOT"/>.</summary>
public class ReaderSlotBusyException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><c>MDBX_EREMOTE</c>, a system error code.</summary>
public class RemoteMediaException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_BUSY"/>.</summary>
public class SomethingBusyException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_THREAD_MISMATCH"/>.</summary>
public class ThreadMismatchException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_TXN_FULL"/>.</summary>
public class TransactionFullException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_TXN_OVERLAPPING"/>.</summary>
public class TransactionOverlappingException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_DUPLICATED_LCK"/>.</summary>
public class DuplicatedLckFileException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_DANGLING_DBI"/>.</summary>
public class DanglingMapIdException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_OUSTED"/>.</summary>
public class TransactionOustedException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_MVCC_RETARDED"/>.</summary>
public class MvccRetardedException(MDBX_error error, string message) : MdbxException(error, message);

/// <summary><see cref="MDBX_error.MDBX_LAGGARD_READER"/>.</summary>
public class LaggardReaderException(MDBX_error error, string message) : MdbxException(error, message);
