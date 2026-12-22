// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The tests that skip themselves without ffmpeg run in one CI job (video-tests.yml), which finds them by their mark and
/// starts only for certain files. A new one without the mark, or in a file the job does not look at, would never run.
/// </summary>
public sealed class VideoTestsInCiTests
{
    private const string Tests = "test/Blocwerk.Core.Tests";

    [Fact]
    public void ATestThatNeedsFfmpeg_IsMarked_AndItsFileStartsTheJob()
    {
        var root = FeedBulkSiteScanner.RepoRoot();
        var starts = StartingFiles(File.ReadAllText(Path.Combine(root, ".github", "workflows", "video-tests.yml")));
        var needing = Directory.EnumerateFiles(Path.Combine(root, Tests), "*.cs", SearchOption.AllDirectories)
            .Select(f => (Path: Path.GetRelativePath(root, f).Replace('\\', '/'), Text: File.ReadAllText(f)))
            .Where(f => !f.Path.Contains("/obj/", StringComparison.Ordinal) && !f.Path.Contains("/bin/", StringComparison.Ordinal))
            .Where(f => Regex.IsMatch(f.Text, @"Skip\.If(Not)?\([^;]*ffmpeg", RegexOptions.IgnoreCase))
            .ToList();

        Assert.NotEmpty(needing);
        Assert.All(needing, f =>
        {
            Assert.True(f.Text.Contains("[Trait(\"Needs\", \"ffmpeg\")]", StringComparison.Ordinal), $"{f.Path} has no Needs=ffmpeg mark");
            Assert.True(starts.Any(s => s.IsMatch(f.Path)), $"a change of {f.Path} does not start video-tests.yml");
        });
    }

    // The path patterns of the workflow: ** is any folders, * any part of a name.
    private static List<Regex> StartingFiles(string workflow) =>
        Regex.Matches(workflow, @"(?m)^      - '([^']+)'$")
            .Select(m => Regex.Escape(m.Groups[1].Value).Replace(@"\*\*/", "(.*/)?").Replace(@"\*", "[^/]*"))
            .Select(pattern => new Regex($"^{pattern}$"))
            .ToList();
}
