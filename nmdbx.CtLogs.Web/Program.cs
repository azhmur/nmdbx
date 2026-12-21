using nmdbx;
using nmdbx.CtLogs.Web;

Native.mdbx_setup_debug(MDBX_log_level.MDBX_LOG_WARN, MDBX_debug_flags.MDBX_DBG_DONTCHANGE, Native.MDBX_LOGGER_DONTCHANGE);

var builder = WebApplication.CreateBuilder(args);
var path = Path.GetFullPath(builder.Configuration["db"] ?? "ctlogs.mdbx");
builder.Services.AddControllers();
builder.Services.AddSingleton(_ => new ReadDatabase(path));
builder.Services.AddSingleton<DatabaseMonitor>();
builder.Services.AddHostedService(services => services.GetRequiredService<DatabaseMonitor>());

var app = builder.Build();
app.Logger.LogInformation("Monitoring {Database} read-only", path);
app.UseStaticFiles();
app.MapControllers();
app.Run();
