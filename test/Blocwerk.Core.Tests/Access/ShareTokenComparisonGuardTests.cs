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

    /// <summary>File and why it may still compare a token. These compare page state, they don't open a wall.</summary>
    private static readonly Dictionary<string, string> Allowed = new()
    {
        ["src/Blocwerk.Core/Access/WallReadGrants.cs"] = "the grant itself",
        ["src/Blocwerk.Core/Services/ChangeJournalPreflight.cs"] = "diffs a journalled column value; opens no wall",
        ["src/Blocwerk.Web/State/WallPageMemory.cs"] = "finds a remembered page entry; opens no wall",
        ["src/Blocwerk.Web/Components/Pages/Walls/WallDetail.razor"] = "has the page loaded this token already; opens no wall",
        ["src/Blocwerk.Web/Components/Pages/Walls/BoulderDetail.razor"] = "has the page loaded this token already; opens no wall",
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
            if (Allowed.ContainsKey(relative))
            {
                continue;
            }

            foreach (var line in File.ReadLines(file).Where(l => !IsComment(l)))
            {
                if (Comparison().IsMatch(line))
                {
                    offenders.Add($"{relative}: {line.Trim()}");
                }
            }
        }

        Assert.Empty(offenders);
    }

    private static bool IsComment(string line) =>
        line.TrimStart() is var t && (t.StartsWith("//", StringComparison.Ordinal) || t.StartsWith("*", StringComparison.Ordinal) || t.StartsWith("/*", StringComparison.Ordinal));

    [GeneratedRegex(@"(?i)sharetoken\s*(==|!=(?!\s*null))|(==|!=)\s*[\w.]*sharetoken|\bEquals\([^)]*sharetoken")]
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
