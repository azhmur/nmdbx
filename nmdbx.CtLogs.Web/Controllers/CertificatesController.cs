using Microsoft.AspNetCore.Mvc;
using nmdbx.CtLogs.Entities;

namespace nmdbx.CtLogs.Web.Controllers;

[ApiController]
[Route("api/certificates")]
public sealed class CertificatesController(ReadDatabase database, DatabaseMonitor monitor) : ControllerBase
{
    [HttpGet]
    public IActionResult Get([FromQuery] string? domain, [FromQuery] ulong? before)
    {
        Response.Headers.CacheControl = "no-store";
        if (monitor.Latest.Error is { } error)
        {
            return Problem(error, statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        // MVC binds an empty query string to null. Only an omitted domain requests all certificates.
        if (Request.Query.ContainsKey("domain"))
        {
            domain = CertificateMetadata.NormalizeDomain(domain?.Trim() ?? string.Empty);
            var host = domain.StartsWith("*.", StringComparison.Ordinal) ? domain[2..] : domain;
            if (domain.Length > 253 || Uri.CheckHostName(host) != UriHostNameType.Dns)
            {
                return Problem("Enter a DNS name such as example.com or *.example.com.", statusCode: StatusCodes.Status400BadRequest);
            }
        }

        try
        {
            var page = database.Read(env => DomainSearch.Read(env, domain, before));
            return Ok(new
            {
                Database = database.Name,
                Format = Store.FormatVersion,
                Domain = domain,
                page.Total,
                page.Items,
                page.Next,
            });
        }
        catch (InvalidDataException ex)
        {
            return Problem(ex.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (DbUnableExtendException)
        {
            return Problem("The database is growing. Retry the search.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }
}
