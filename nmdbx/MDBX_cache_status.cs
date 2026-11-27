namespace libmdbx;

/// <summary>Cache entry status returned by <c>mdbx_cache_get()</c>.</summary>
public enum MDBX_cache_status : int
{
    /** The error other than MDBX_NOTFOUND has occurred.
     *  There is no correct result since an error has occurred that is not related
     *  to the absence of the desired key-value pair.
     *  The given cache entry has not been changed. */
    MDBX_CACHE_ERROR = -3,

    /** The result was obtained by bypassing the cache, because
     *  the transaction is too old to using the cache entry.
     *  The cache entry reflects a newer version of the data that is unavailable within
     *  an MVCC-snapshot used by current transaction.
     *  The given cache entry has not been changed.
     *  The result of getting a value is correct until the transaction end. */
    MDBX_CACHE_BEHIND = -2,

    /** The result of getting a value is correct, but it cannot be cached since there
     *  the ABA-like issue is in the data history, either other similar reason.
     *  When a cache entry is used by different threads reading different MVCC snapshots,
     *  there may be a situation in which the key and associated value are missing from the old
     *  and new MVCC snapshots, but are present in one of the MVCC snapshots between ones.
     *  In such circumstances the result from the cache may be false negative, therefore,
     *  in order to avoid an incorrect result, a search is performed bypassing cache.
     *  The given cache entry has not been changed.
     *  The result of getting a value is correct until the transaction end. */
    MDBX_CACHE_UNABLE = -1,

    /** The result was obtained by bypassing the cache, because
     *  the given cache entry being updated by another thread.
     *  When accessing the cache entry, a race condition was detected with its update by another thread.
     *  Therefore, the result was obtained without using the cache entry and without affecting an operation of other
     *  threads using it, including the ones performing an update. For a read transaction, the result is correct until
     *  the transaction end. For a write transactions, the result is correct until the value is explicitly changed or
     *  the transaction is completed. */
    MDBX_CACHE_RACE = 0,

    /** The result of getting a value is correct, but it cannot be cached since
     *  the changes have not been committed.
     *  The requested value of a pair is in a dirty state itself or on a dirty page with other updated items.
     *  This cache entry has not been changed because the corresponding data changes have not yet been committed
     *  and could be aborted.
     *  The result of the get operation and data value are valid within the current write transaction
     *  until any next modification. */
    MDBX_CACHE_DIRTY = 1,

    /** The result of getting a value is correct and was retrieved from the cache entry which is untouched.
     *  There were no changes in the cached data after the last check.
     *  The given cache entry was not altered as it is complete up-to-date.
     *  For a read transaction, the result is correct until the transaction end.
     *  For a write transactions, the result is correct until the value is explicitly changed
     *  or the transaction is completed. */
    MDBX_CACHE_HIT = 2,

    /** The result of getting a value is correct and has been retrieved from the cache, which has been
     *  altered to reflect recently committed transactions.
     *  There were no changes in the cached data after the last check.
     *  The given cache entry has been slightly updated to reflect the relevance of the data for recent committed
     *  transaction(s). For a read transaction, the result is correct until the transaction end. For a write transactions,
     *  the result is correct until the value is explicitly changed or the transaction is completed. */
    MDBX_CACHE_CONFIRMED = 3,

    /** The result of getting a value is correct and corresponds to the fresh data read from the database,
     *  which also putted into the cache entry.
     *  After the last check, either the value of the requested pair itself changed,
     *  or it was moved to a new page due to the updating of neighboring items.
     *  The given cache entry has been completely updated to reflect the actual data.
     *  For a read transaction, the result is correct until the transaction end.
     *  For a write transactions, the result is correct until the value is explicitly changed
     *  or the transaction is completed. */
    MDBX_CACHE_REFRESHED = 4,
}
