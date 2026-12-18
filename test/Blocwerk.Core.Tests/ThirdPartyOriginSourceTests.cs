// <copyright file="ThirdPartyOriginSourceTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The privacy page promises that no third-party service is contacted when a page loads. These source assertions hold the
/// app shell and the Content-Security-Policy to it: every origin is the instance itself, and the web fonts are files it serves.
/// </summary>
public class ThirdPartyOriginSourceTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [Fact]
    public void AppShell_LoadsNothingFromAnotherOrigin()
    {
        var shell = Read("src/Blocwerk.Web/Components/BlocwerkApp.razor");

        // The only absolute URLs a shell may carry are XML-namespace style identifiers; no link, script or preconnect points off-site.
        var offSite = Regex.Matches(shell, "(?:href|src)\\s*=\\s*\"(?:https?:)?//", RegexOptions.IgnoreCase);
        Assert.Empty(offSite);
        Assert.DoesNotContain("preconnect", shell, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("googleapis", shell, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("gstatic", shell, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("@Assets[\"css/fonts.css\"]", shell, StringComparison.Ordinal);
    }

    [Fact]
    public void ContentSecurityPolicy_NamesNoHost()
    {
        var program = Read("src/Blocwerk.Web/Program.cs");
        var start = program.IndexOf("headers[\"Content-Security-Policy\"]", StringComparison.Ordinal);
        Assert.True(start > 0, "Program.cs sets the Content-Security-Policy header");
        var end = program.IndexOf("frame-ancestors 'none'", start, StringComparison.Ordinal);
        Assert.True(end > start, "the policy ends with frame-ancestors");
        var policy = program[start..end];

        Assert.DoesNotContain("https://", policy, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("http://", policy, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("font-src 'self'; ", policy, StringComparison.Ordinal);
        Assert.Contains("default-src 'self'; ", policy, StringComparison.Ordinal);
    }

    [Fact]
    public void WebFonts_AreFilesTheInstanceServes()
    {
        var css = Read("src/Blocwerk.Web/wwwroot/css/fonts.css");
        Assert.DoesNotContain("http", css, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("font-display: swap", css, StringComparison.Ordinal);

        var worker = Read("src/Blocwerk.Web/wwwroot/js/service-worker.js");
        var files = Regex.Matches(css, "url\\('\\.\\./fonts/([a-z-]+\\.woff2)'\\)").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(4, files.Count);
        foreach (var file in files)
        {
            Assert.True(File.Exists(Path.Combine(RepoRoot, "src/Blocwerk.Web/wwwroot/fonts", file)), file + " is shipped");
            Assert.Contains("'/fonts/" + file + "'", worker, StringComparison.Ordinal);
        }

        Assert.True(File.Exists(Path.Combine(RepoRoot, "src/Blocwerk.Web/wwwroot/fonts/OFL-BricolageGrotesque.txt")));
        Assert.True(File.Exists(Path.Combine(RepoRoot, "src/Blocwerk.Web/wwwroot/fonts/OFL-Manrope.txt")));
    }

    private static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot, relative));

    private static string FindRepoRoot([CallerFilePath] string thisFile = "")
    {
        var dir = new FileInfo(thisFile).Directory;
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Blocwerk.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return dir.FullName;
    }
}
