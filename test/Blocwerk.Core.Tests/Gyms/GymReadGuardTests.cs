// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// A deleted gym is left out of every read of gyms by the context's own filter. A read that skips the filters sees it
/// again, so each one is listed here with why that is right. A new one has to be added, or read without skipping.
/// </summary>
public sealed class GymReadGuardTests
{
    private static readonly Dictionary<string, (int Reads, string Why)> Skipping = new()
    {
        ["Blocwerk.Core/Grades/GradeVoteQuery.cs"] = (1, "refuses a change of a deleted gym's boulder"),
        ["Blocwerk.Core/Demo/DemoWallCopy.cs"] = (1, "takes the source gym's \"only our own runners\" over to the demo wall, no gym is shown"),
        ["Blocwerk.Core/OwnRunners/OwnRunnersOnlyStatus.cs"] = (1, "whether the wall's gym has the switch; the page has checked who may see the wall"),
        ["Blocwerk.Core/OwnRunners/OwnRunnersOnlyWalls.cs"] = (2, "which walls only use their own runners, ids only; a deleted gym's walls stay switched"),
        ["Blocwerk.Core/Services/Sessions/SessionDetails.cs"] = (1, "names the gym on the climber's own session, also SessionService's"),
        ["Blocwerk.Core/Gyms/SectionPlaces.cs"] = (3, "names the place in the climber's own log"),
        ["Blocwerk.Core/Services/Activities/AscentLog.cs"] = (1, "names the gym of the climber's own climb"),
        ["Blocwerk.Core/Services/Sessions/PastSessionChangeService.Overlap.cs"] = (1, "names the gym of the climber's own session"),
        ["Blocwerk.Core/Gyms/GymAccountChanges.cs"] = (2, "takes a deleted or merged account off 'deleted by'"),
        ["Blocwerk.Core/Gyms/Removal/GymRemovalSweep.cs"] = (1, "looks for deleted gyms on purpose"),
    };

    [Fact]
    public void EveryReadOfGymsThatSkipsTheFilters_IsListed()
    {
        var found = Directory.EnumerateFiles(Source(), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(f => (File: Path.GetRelativePath(Source(), f).Replace('\\', '/'), Reads: Regex.Count(File.ReadAllText(f), @"\bGyms\s*\.IgnoreQueryFilters\(")))
            .Where(f => f.Reads > 0)
            .ToDictionary(f => f.File, f => f.Reads);

        Assert.Equal(
            Skipping.OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => (s.Key, s.Value.Reads)),
            found.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => (f.Key, f.Value)));
    }

    private static string Source()
    {
        var at = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(at.FullName, "src", "Blocwerk.Core")))
        {
            at = at.Parent ?? throw new InvalidOperationException("No source tree above the test output");
        }

        return Path.Combine(at.FullName, "src");
    }
}
