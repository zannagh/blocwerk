// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Blocwerk.Core.Tests.Access;

/// <summary>
/// Keeps <c>Wall.IsPublic</c> read in one place: <c>PublicWalls</c> and the query filters of the context. Anything else that wants to
/// know whether a wall is public asks <c>PublicWalls</c>, so the rule can't be written two ways.
/// </summary>
public partial class IsPublicReaderGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly HashSet<string> Allowed =
    [
        "src/Blocwerk.Core/Access/PublicWalls.cs",
        "src/Blocwerk.Core/Gyms/Removal/GymRemoval.cs", // ends the flag of a wall leaving a deleted gym, and says so
        "src/Blocwerk.Core/Data/BlocwerkDbContext.cs",
        "src/Blocwerk.Core/Data/BlocwerkDbContext.PublicSets.cs",
    ];

    [Fact]
    public void NothingReadsTheFlagOutsidePublicWallsAndTheFilter()
    {
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepoRoot, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
                && !f.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            var relative = Path.GetRelativePath(RepoRoot, file).Replace(Path.DirectorySeparatorChar, '/');
            if (Allowed.Contains(relative))
            {
                continue;
            }

            foreach (var line in File.ReadLines(file).Where(l => !IsComment(l)))
            {
                if (Reader().IsMatch(line))
                {
                    offenders.Add($"{relative}: {line.Trim()}");
                }
            }
        }

        Assert.Empty(offenders);
    }

    // A member access, a nameof, an object-initialiser or assignment (`IsPublic = …`), or the column by its name in a string.
    [GeneratedRegex(@"\.IsPublic\b|nameof\(\w*\.?IsPublic\)|\bIsPublic\s*=(?!=)|""IsPublic""")]
    private static partial Regex Reader();

    private static bool IsComment(string line) =>
        line.TrimStart() is var t && (t.StartsWith("//", StringComparison.Ordinal) || t.StartsWith('*') || t.StartsWith("/*", StringComparison.Ordinal));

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
