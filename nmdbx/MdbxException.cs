namespace libmdbx;

/// <summary>An error returned by libmdbx.</summary>
public class MdbxException(MDBX_error error, string message) : ApplicationException(message)
{
    /// <summary>The error code returned by libmdbx.</summary>
    public MDBX_error Error { get; } = error;
}
