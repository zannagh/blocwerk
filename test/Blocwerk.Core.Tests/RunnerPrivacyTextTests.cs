// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Blocwerk.Core.Tests;

/// <summary>What people are told about the computers that process photos and scans (docs/scan-processing.md).</summary>
public sealed class RunnerPrivacyTextTests
{
    [Fact]
    public void ThePrivacyPage_SaysWhoProcessesPhotosAndScans_WhatTheyGet_AndForHowLong()
    {
        var page = Text("Privacy.razor");

        foreach (var claim in new[]
        {
            "on the server or on another computer",
            "which can stand elsewhere and hold copies while they work",
            "also when the wall's own runner is busy or switched off",
            "They cannot stop a shared runner that belongs to an administrator from processing the wall's scans",
            "It gets a wall's photos only after an admin of that wall approved it",
            "it may also process a wall's scans, and that needs no approval",
            "It works for every wall and cannot be turned off for one",
            "It does not get your name, your e-mail address or the number of your account",
            "From the photos of a scan the place is removed before a runner gets them, but other details stay in them",
            "If the place cannot be removed from a photo, no runner gets the scan",
            "The videos and the other recordings of a scan go to the runner as they were uploaded",
            "a scan until nothing in it has changed for three days and this server says that no job needs it any more",
            "A runner with older software keeps such a scan until somebody deletes it",
            "Owners of runners",
        })
        {
            Assert.Contains(claim, page, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheRunnerPanel_NoLongerSaysThatPhotosStayOnTheServer()
    {
        var panel = Text(Path.Combine("Walls", "WallGpuRunnersPanel.razor"));

        Assert.DoesNotContain("stays on this server", panel, StringComparison.Ordinal);
        Assert.Contains("wall's scans without the tick", panel, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTick_NamesEveryKindOfWorkItAllows()
    {
        Assert.Contains(
            "Let this runner work on this wall's photos (3D view, textures, finding holds)",
            Text(Path.Combine("Walls", "GpuRunnerRow.razor")),
            StringComparison.Ordinal);
    }

    private static string Text(string page, [CallerFilePath] string thisFile = "")
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", ".."));
        return Regex.Replace(File.ReadAllText(Path.Combine(root, "src", "Blocwerk.Web", "Components", "Pages", page)), @"\s+", " ");
    }
}
