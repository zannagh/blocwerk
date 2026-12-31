// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.ScanView;
using NSubstitute;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>Scan imagery for the editor's panels, as the scan view service answers it.</summary>
internal static class EditorScans
{
    /// <summary>The hash of the photo <see cref="EditorPlaces.Panel"/> shows.</summary>
    public const string Shown = "shown";

    /// <summary>The next panel's.</summary>
    public const string NextShown = "next";

    /// <summary>A scan of the panel, made from the photo <paramref name="original"/> and read for the shown one.</summary>
    public static IScanViewService Of(string original)
    {
        var scans = Substitute.For<IScanViewService>();
        scans.GetAsync(default).ReturnsForAnyArgs(Document((EditorWall.Panel, original, Shown)));
        return scans;
    }

    public static ScanViewDocument Document(params (Guid Panel, string Original, string Shown)[] panels) =>
        new(1, EditorWall.WallId, [.. panels.Select(Panel)], null);

    private static ScanViewPanel Panel((Guid Panel, string Original, string Shown) panel)
    {
        var levels = new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["1"] = new Dictionary<string, string> { ["0_0"] = "tile" },
        };
        return new ScanViewPanel(panel.Panel, panel.Original, 1000, 1000, 1000, [1.5, 3], levels, null, ShownPhotoSha: panel.Shown);
    }
}
