// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.WallTraining;

/// <summary>
/// Where the guest cookie counts: Wall Training's own pages, the tools page that links to them, the live connection
/// those pages use, and the browser's upload and preview. On every other route, the app's and the API's included, the
/// cookie is not looked at.
/// </summary>
public static class TrainingGuestPaths
{
    private static readonly PathString[] Allowed = ["/wall-training", "/tools", "/_blazor", "/api/wall-training/projects"];

    public static bool Allows(PathString path) => Allowed.Any(a => path.StartsWithSegments(a, StringComparison.OrdinalIgnoreCase));
}
