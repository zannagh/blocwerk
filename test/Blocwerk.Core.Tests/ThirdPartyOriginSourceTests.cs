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

    // A tag that makes the browser fetch something by itself when the page loads (a plain <a href> is a link the user follows).
    private static readonly Regex LoadingTag = new(
        "<(?:link|script|img|iframe|source|video|audio|embed|object|track|input|form)\\b[^>]*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline);

    private static readonly Regex OffSiteAttribute = new(
        "\\b(?:href|src|srcset|poster|data|action|formaction)\\s*=\\s*(?:\"\\s*|'\\s*)(?:https?:)?//",
        RegexOptions.IgnoreCase);

    private static readonly Regex OffSiteCssUrl = new(
        "(?:@import\\s*(?:url\\(\\s*)?|url\\(\\s*)[\"']?\\s*(?:https?:)?//",
        RegexOptions.IgnoreCase);

    [Fact]
    public void AppShell_LoadsNothingFromAnotherOrigin()
    {
        var shell = Read("src/Blocwerk.Web/Components/BlocwerkApp.razor");

        Assert.DoesNotContain("preconnect", shell, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("dns-prefetch", shell, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("googleapis", shell, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("gstatic", shell, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("@Assets[\"css/fonts.css\"]", shell, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryPageShellAndLayout_LoadsNothingFromAnotherOrigin()
    {
        var files = SourceFiles("*.razor").Concat(SourceFiles("*.html")).Concat(SourceFiles("*.cshtml")).ToList();
        Assert.Contains(files, f => f.EndsWith("offline.html", StringComparison.Ordinal));
        Assert.Contains(files, f => f.EndsWith("OfflineClientShell.razor", StringComparison.Ordinal));
        Assert.Contains(files, f => f.EndsWith("MainLayout.razor", StringComparison.Ordinal));
        Assert.Contains(files, f => f.EndsWith("ClientLayout.razor", StringComparison.Ordinal));

        var offenders = new List<string>();
        foreach (var file in files)
        {
            foreach (Match tag in LoadingTag.Matches(File.ReadAllText(file)))
            {
                if (OffSiteAttribute.IsMatch(tag.Value))
                {
                    offenders.Add(Path.GetRelativePath(RepoRoot, file) + ": " + tag.Value.Trim());
                }
            }
        }

        Assert.True(offenders.Count == 0, "pages must not load from another origin:\n" + string.Join("\n", offenders));
    }

    [Fact]
    public void EveryStylesheetUnderWwwroot_ReferencesNoOtherOrigin()
    {
        var sheets = Directory.EnumerateFiles(Path.Combine(RepoRoot, "src"), "*.css", SearchOption.AllDirectories)
            .Where(f => f.Contains(Path.DirectorySeparatorChar + "wwwroot" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .ToList();
        Assert.Contains(sheets, f => f.EndsWith("fonts.css", StringComparison.Ordinal));

        var offenders = sheets.Where(f => OffSiteCssUrl.IsMatch(File.ReadAllText(f))).Select(f => Path.GetRelativePath(RepoRoot, f)).ToList();
        Assert.True(offenders.Count == 0, "stylesheets must not import or url() another origin:\n" + string.Join("\n", offenders));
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
        Assert.Equal(9, files.Count);
        foreach (var file in files)
        {
            Assert.True(File.Exists(Path.Combine(RepoRoot, "src/Blocwerk.Web/wwwroot/fonts", file)), file + " is shipped");

            // Only the subsets every page uses are precached; the others load when text in their range appears.
            var core = file.EndsWith("-latin.woff2", StringComparison.Ordinal) || file.EndsWith("-latin-ext.woff2", StringComparison.Ordinal);
            Assert.Equal(core, worker.Contains("'/fonts/" + file + "'", StringComparison.Ordinal));
        }

        Assert.True(File.Exists(Path.Combine(RepoRoot, "src/Blocwerk.Web/wwwroot/fonts/OFL-BricolageGrotesque.txt")));
        Assert.True(File.Exists(Path.Combine(RepoRoot, "src/Blocwerk.Web/wwwroot/fonts/OFL-Manrope.txt")));
    }

    private static IEnumerable<string> SourceFiles(string pattern) =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot, "src"), pattern, SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !f.Contains(Path.DirectorySeparatorChar + "lib" + Path.DirectorySeparatorChar, StringComparison.Ordinal));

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
