using Microsoft.AspNetCore.Mvc;

namespace nmdbx.CtLogs.Web.Controllers;

public sealed class PagesController : ControllerBase
{
    [HttpGet("/")]
    [HttpHead("/")]
    [HttpGet("/search")]
    [HttpHead("/search")]
    public IActionResult Index() => File("~/index.html", "text/html; charset=utf-8");
}
