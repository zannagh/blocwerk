// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The Apple app site association file: which links of this site the iOS app opens itself (universal links). Apple
/// fetches it when the app is installed, for each domain in the app's <c>applinks:</c> entitlement (blocwerk.app only),
/// so on any other host it is served but never read.
/// </summary>
/// <remarks>
/// The links the app handles natively: joining by invite (<c>/join/…</c>), visitor links (<c>/visit/…</c>), the walls
/// with their boulders and share links (<c>/walls/…</c>, which holds <c>/walls/{w}/shared/{token}</c>), and a gym with its
/// setting plan, sections and boulders. A gym's other pages (adding, settings, reports, the map) are the web's alone and
/// stay in the browser. Anonymous, plain JSON with no redirect, as Apple requires; cached for an hour.
/// </remarks>
[ApiController]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class AppleAppSiteAssociationController : ControllerBase
{
    /// <summary>The iOS app: team id and bundle id.</summary>
    public const string AppId = "5MAFJY995R.me.zannagh.blocwerk.ios";

    /// <summary>The path patterns the app opens.</summary>
    public static readonly IReadOnlyList<string> Paths =
    [
        "/join/*", "/visit/*", "/walls/*",
        $"/gyms/{Id}", $"/gyms/{Id}/plan", $"/gyms/{Id}/sections/{Id}", $"/gyms/{Id}/boulders/{Id}",
    ];

    // One id in a pattern ("?" is one character): "/gyms/*" would also take "create", "suggest" and every page below a gym.
    private const string Id = "????????-????-????-????-????????????";

    /// <summary>The file, at the one path Apple reads it from.</summary>
    [HttpGet("/.well-known/apple-app-site-association")]
    [Produces("application/json")]
    public IActionResult Get()
    {
        Response.Headers.CacheControl = "public, max-age=3600";
        return new JsonResult(Document);
    }

    /// <summary>The association document.</summary>
    internal static object Document { get; } = new
    {
        applinks = new
        {
            details = new[]
            {
                new
                {
                    appIDs = new[] { AppId },
                    components = Paths.Select(p => new Dictionary<string, string> { ["/"] = p }).ToArray(),
                },
            },
        },
    };
}
