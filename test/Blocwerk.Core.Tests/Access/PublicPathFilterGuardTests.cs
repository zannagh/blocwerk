// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;

namespace Blocwerk.Core.Tests.Access;

/// <summary>
/// No code that is handed a public-only context lifts its filters: <c>IgnoreQueryFilters()</c> there would open every
/// closed set at once. The files below are the public read path; a file added to it belongs in the list, and a lifted
/// filter needs an entry in the (empty) allow-list with its reason.
/// </summary>
public sealed class PublicPathFilterGuardTests
{
    private static readonly string[] PublicPath =
    [
        "src/Blocwerk.Core/Access/PublicWalls.cs",
        "src/Blocwerk.Core/Assets/Resolution/PublicAssetLookups.cs",
        "src/Blocwerk.Core/Assets/DataDocs/PublicDocumentBuilder.cs",
        "src/Blocwerk.Core/Services/LiveWallHolds.cs",
        "src/Blocwerk.Core/Services/WallStyleQueries.cs",
        "src/Blocwerk.Core/Services/WallHoldTypeQueries.cs",
    ];

    /// <summary>"file: trimmed line" entries that may lift a filter on the public path, each with a reason beside it.</summary>
    private static readonly HashSet<string> Allowed = [];

    [Fact]
    public void NothingOnThePublicReadPath_LiftsAQueryFilter()
    {
        var root = FindRepoRoot();
        var offenders = new List<string>();
        foreach (var relative in PublicPath)
        {
            var file = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(file), $"{relative} moved: update the public path list");
            offenders.AddRange(File.ReadLines(file)
                .Select(l => l.Trim())
                .Where(l => !l.StartsWith("//", StringComparison.Ordinal) && !l.StartsWith('*'))
                .Where(l => l.Contains("IgnoreQueryFilters", StringComparison.Ordinal))
                .Select(l => $"{relative}: {l}")
                .Where(o => !Allowed.Contains(o)));
        }

        Assert.Empty(offenders);
    }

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
