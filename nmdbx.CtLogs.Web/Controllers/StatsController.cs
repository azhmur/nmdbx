using Microsoft.AspNetCore.Mvc;

namespace nmdbx.CtLogs.Web.Controllers;

[ApiController]
[Route("api/stats")]
public sealed class StatsController(DatabaseMonitor monitor) : ControllerBase
{
    [HttpGet]
    public IActionResult Get()
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(monitor.Latest);
    }
}
