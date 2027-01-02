// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Blocwerk.Core.Tests.Access;

/// <summary>
/// Keeps <see cref="Blocwerk.Core.Access.WallReadGrants"/> the one place that compares a share token with a wall's. A read
/// that a token opens asks there, so a new kind of grant is added once and a read can't forget it.
/// </summary>
public partial class ShareTokenComparisonGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    /// <summary>Files that may still name a share token in a comparison, and for each only the lines that may.</summary>
    private static readonly Dictionary<string, string[]> Allowed = new()
    {
        // The grant itself.
        ["src/Blocwerk.Core/Access/WallReadGrants.cs"] = ["ShareToken == shareToken"],
        ["src/Blocwerk.Core/Services/ChangeJournalPreflight.cs"] = ["share.Before != tokens.ShareToken"],
        ["src/Blocwerk.Web/State/WallPageMemory.cs"] = ["e.ShareToken == shareToken"],
        ["src/Blocwerk.Web/Components/Pages/Walls/WallDetail.Reload.cs"] = ["_loadedShareToken == ShareToken"],
        ["src/Blocwerk.Web/Components/Pages/Walls/BoulderDetail.Route.cs"] = ["_loadedShareToken == ShareToken"],
    };

    [Fact]
    public void NoCodeOutsideTheGrantComparesAShareTokenWithAWalls()
    {
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepoRoot, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
                && !f.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            var relative = Path.GetRelativePath(RepoRoot, file).Replace(Path.DirectorySeparatorChar, '/');
            var allowedLines = Allowed.GetValueOrDefault(relative) ?? [];
            foreach (var line in File.ReadLines(file).Where(l => !IsComment(l)))
            {
                if (Comparison().IsMatch(line) && !allowedLines.Any(a => line.Contains(a, StringComparison.Ordinal)))
                {
                    offenders.Add($"{relative}: {line.Trim()}");
                }
            }
        }

        Assert.Empty(offenders);
    }

    private static bool IsComment(string line) =>
        line.TrimStart() is var t && (t.StartsWith("//", StringComparison.Ordinal) || t.StartsWith("*", StringComparison.Ordinal) || t.StartsWith("/*", StringComparison.Ordinal));

    [GeneratedRegex(@"(?i)sharetoken\s*(==|!=(?!\s*null))|(==|!=)\s*[\w.]*sharetoken|\bEquals\([^)]*sharetoken|sharetoken\s*\.\s*(Equals|Contains|StartsWith|EndsWith|CompareTo)\b|\.Contains\([^)]*sharetoken|sharetoken\s+is\s+(?!(not\s+)?null\b|\{\s*\w*\s*\}|\{\s*\}\s*\w+)")]
    private static partial Regex Comparison();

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
