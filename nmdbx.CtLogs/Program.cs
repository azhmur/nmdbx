using DotMake.CommandLine;
using nmdbx;
using nmdbx.CtLogs;
using nmdbx.CtLogs.Commands;

// libmdbx logs notices, e.g. of the growth of the file, to stderr: only warnings and errors, which the live view of run
// can live with.
Native.mdbx_setup_debug(MDBX_log_level.MDBX_LOG_WARN, MDBX_debug_flags.MDBX_DBG_DONTCHANGE, Native.MDBX_LOGGER_DONTCHANGE);

// The commands are the classes of Commands, which a source generator turns into System.CommandLine commands.
// After Ctrl+C, the logs commit the entries they buffered, which takes longer than the default 2 seconds before the
// process is ended.
try
{
    return await Cli.RunAsync<CtLogsCommand>(args, new CliSettings { ProcessTerminationTimeout = TimeSpan.FromMinutes(1) });
}
catch (StoreFormatException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 2;
}
