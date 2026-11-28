using Klarix.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Klarix.Api.Controllers;

// Data for the About page. The third-party licence list is generated at release time
// (THIRD-PARTY-NOTICES.md) and shipped next to the binaries by the csproj. Any signed-in user may
// read it (not anonymous: the exact dependency versions help someone probing for known
// vulnerabilities, while the licence texts themselves are no secret).
[ApiController]
[Route("api/about")]
[Authorize]
public class AboutController(ILogger<AboutController> logger) : ApiControllerBase
{
    public const string LicensesFileName = "THIRD-PARTY-NOTICES.md";

    // Far above the real file (a few hundred KB at most); a guard against serving a wrong file.
    private const long MaxBytes = 5 * 1024 * 1024;

    [HttpGet("licenses")]
    public async Task<IActionResult> Licenses()
    {
        var path = Path.Combine(AppContext.BaseDirectory, LicensesFileName);
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                logger.LogWarning("{File} fehlt neben dem Programm ({Path}); die Lizenzseite bleibt leer.", LicensesFileName, path);
                return NotFoundError("Die Lizenzliste ist in dieser Installation nicht enthalten.");
            }
            if (info.Length > MaxBytes)
                return Fail(StatusCodes.Status500InternalServerError, ErrorCodes.Internal, "Die Lizenzliste ist ungültig (zu groß).");

            var text = await System.IO.File.ReadAllTextAsync(path);
            return Content(text, "text/markdown; charset=utf-8");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail(StatusCodes.Status500InternalServerError, ErrorCodes.Internal,
                "Die Lizenzliste konnte nicht gelesen werden.", ex);
        }
    }
}
