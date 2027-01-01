// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The Android asset links file: which signing keys of the Android app may show this site without the browser's bar
/// (Trusted Web Activity) and take its links (app links). Android and the browser fetch it from the host named in the
/// app, which is blocwerk.app only.
/// </summary>
/// <remarks>
/// Anonymous, plain JSON with no redirect, as Android requires; cached for an hour. 404 while no fingerprint is set
/// (<see cref="AndroidAppSettings"/>).
/// </remarks>
[ApiController]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class AndroidAssetLinksController : ControllerBase
{
    /// <summary>The Android app's package name.</summary>
    public const string PackageName = "me.zannagh.blocwerk";

    private readonly BlocwerkSettings settings;

    public AndroidAssetLinksController(BlocwerkSettings settings)
    {
        this.settings = settings;
    }

    /// <summary>The file, at the one path Android reads it from.</summary>
    [HttpGet("/.well-known/assetlinks.json")]
    [Produces("application/json")]
    public IActionResult Get()
    {
        if (settings.AndroidCertFingerprints.Count == 0)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "public, max-age=3600";
        return new JsonResult(new[]
        {
            new
            {
                relation = new[] { "delegate_permission/common.handle_all_urls" },
                target = new
                {
                    @namespace = "android_app",
                    package_name = PackageName,
                    sha256_cert_fingerprints = settings.AndroidCertFingerprints,
                },
            },
        });
    }
}
