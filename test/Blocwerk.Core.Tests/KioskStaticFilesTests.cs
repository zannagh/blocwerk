// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Kiosk;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A registered tablet may load every static file the app serves. The files are read from the wwwroot folders, so a new
/// folder that <see cref="KioskRestrictions.AllowedPathPrefixes"/> does not name turns this red; on the tablet each of its
/// files would be answered with a redirect to the wall's page.
/// </summary>
public class KioskStaticFilesTests
{
    /// <summary>Each project's wwwroot and the path its files are served under.</summary>
    [Theory]
    [InlineData("Blocwerk.Web", "")]
    [InlineData("Blocwerk.Client", "/v")]
    [InlineData("Blocwerk.Shared.Ui", "/_content/Blocwerk.Shared.Ui")]
    public void EveryFileInWwwroot_IsServedToATablet(string project, string servedUnder)
    {
        var root = Path.Combine(FeedBulkSiteScanner.RepoRoot(), "src", project, "wwwroot");
        var paths = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
            .Where(file => !file.Split('/').Any(part => part.StartsWith('.')))
            .Select(file => $"{servedUnder}/{file}")
            .ToList();

        Assert.NotEmpty(paths);
        Assert.Empty(paths.Where(path => KioskRestrictions.IsBlockedPath(new PathString(path))));
    }

    /// <summary>What the pages load and no wwwroot folder of ours has, or what must not go missing from one unnoticed.</summary>
    [Theory]
    [InlineData("/_framework/blazor.web.js")]
    [InlineData("/_blazor/initializers")]
    [InlineData("/_content/AnyLibrary/any.js")]
    [InlineData("/manifest.webmanifest")]
    [InlineData("/js/service-worker.js")]
    [InlineData("/fonts/manrope-latin.woff2")]
    public void WhatEveryPageNeeds_IsServedToATablet(string path) =>
        Assert.False(KioskRestrictions.IsBlockedPath(new PathString(path)));
}
