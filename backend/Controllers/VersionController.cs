using Klarix.Api.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Klarix.Api.Controllers;

// Version of the running server. No sign-in (the login page shows it), and nothing but the
// version: no host, path, runtime or database details.
[ApiController]
[Route("api/version")]
[AllowAnonymous]
public class VersionController(VersionService version) : ControllerBase
{
    [HttpGet]
    public IActionResult Get() => Ok(new
    {
        version        = version.Five,        // "v2026.11.12.13.557"
        releaseVersion = version.Release,     // "v2026.11.12"
        channel        = version.ChannelName, // dev | nightly | beta | release
        symbol         = version.Symbol,      // "α" | "β" | "</>"; omitted for a release
        display        = version.Display,     // "v2026.11.12.13.557 (β)", the one readable form
    });
}
