namespace libmdbx.Tests;

/// <summary>Configures libmdbx logging for the whole test run.</summary>
public static class Logging
{
    /// <summary>Hides the debug and notice messages that libmdbx prints by default, so test output stays readable.</summary>
    [Before(TestSession)]
    public static void HideDebugMessages()
        => Native.mdbx_setup_debug(MDBX_log_level.MDBX_LOG_WARN, MDBX_debug_flags.MDBX_DBG_DONTCHANGE, Native.MDBX_LOGGER_DONTCHANGE);
}
