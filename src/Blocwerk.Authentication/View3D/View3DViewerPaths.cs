// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Http;

namespace Blocwerk.Authentication.View3D;

/// <summary>
/// Everything a 3D view session (a visit of <c>View3D</c> scope) may request: its wall's 3D page, that wall's view3d
/// document, images and geometry (textures, masks, splats), the Blazor circuit the page runs on, and static files.
/// Every other page, every other wall and every other API answers 403.
/// </summary>
public static class View3DViewerPaths
{
    /// <summary>The query key of the 3D view token.</summary>
    public const string TokenQueryKey = "vt";

    private static readonly string[] PlumbingPrefixes =
    [
        "/_blazor", "/_framework", "/_content", "/css", "/js", "/lib", "/icons", "/images", "/fonts",
    ];

    private static readonly string[] RootFiles = ["/favicon.ico", "/manifest.webmanifest", "/robots.txt"];

    private static readonly string[] StaticExtensions = [".css", ".js", ".mjs", ".ico", ".png", ".svg", ".woff2", ".webmanifest"];

    /// <summary>The page a session opens, with the boulder it is bound to.</summary>
    public static string PageOf(Guid wallId, Guid? boulderId) =>
        boulderId is { } boulder ? $"/walls/{wallId}/3d?boulder={boulder}" : $"/walls/{wallId}/3d";

    /// <summary>The wall of a 3D page path (<c>/walls/{id}/3d</c>), or null for any other path.</summary>
    public static Guid? WallOfPage(PathString path)
    {
        var parts = (path.Value ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 3
               && parts[0].Equals("walls", StringComparison.OrdinalIgnoreCase)
               && parts[2].Equals("3d", StringComparison.OrdinalIgnoreCase)
               && Guid.TryParse(parts[1], out var wallId)
            ? wallId
            : null;
    }

    /// <summary>True when a session viewing <paramref name="wallId"/> in 3D may make this request.</summary>
    public static bool Allows(HttpRequest request, Guid wallId)
    {
        var path = request.Path;
        if (PlumbingPrefixes.Any(p => path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        var readOnly = HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method);
        if (!readOnly)
        {
            return false;
        }

        return WallOfPage(path) == wallId
               || IsStaticFile(path)
               || WallData(wallId).Any(p => path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase));
    }

    private static IEnumerable<string> WallData(Guid wallId) =>
    [
        $"/api/walls/{wallId}/d/view3d",
        $"/api/walls/{wallId}/a",
        $"/api/walls/{wallId}/geometry",
    ];

    /// <summary>A root-level static file (the app's CSS bundle, its icons): no wall data can be one.</summary>
    private static bool IsStaticFile(PathString path)
    {
        var value = path.Value ?? string.Empty;
        if (RootFiles.Contains(value, StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }

        return value.LastIndexOf('/') == 0 && StaticExtensions.Any(e => value.EndsWith(e, StringComparison.OrdinalIgnoreCase));
    }
}
