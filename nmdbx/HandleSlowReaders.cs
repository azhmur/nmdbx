namespace libmdbx;

/// <summary>The Handle-Slow-Readers callback, see <see cref="Env.SetHandleSlowReaders"/>.</summary>
/// <returns>
/// <c>-2</c> or less on a failure, <c>-1</c> to give up and let the writer fail with <see cref="MDBX_error.MDBX_MAP_FULL"/>,
/// <c>0</c> to make the library check the readers again, <c>1</c> if the reader's transaction was aborted
/// and its slot must be cleared, <c>2</c> or greater if the reader's process was terminated.
/// </returns>
public delegate int HandleSlowReaders(ulong processId, ulong threadId, ulong laggard, uint gap, nuint space, int retry);
