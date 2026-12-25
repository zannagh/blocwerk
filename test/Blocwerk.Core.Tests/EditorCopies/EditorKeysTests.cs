// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// A key works only when the editor claims it from the browser: one that a tool names and the editor forgets to claim is
/// dead. The wall with one photo has every tool, the border's too, which no wall of the browser tests has
/// (<c>wall-editor-keys.spec.mjs</c> presses the others).
/// </summary>
public class EditorKeysTests
{
    [Fact]
    public async Task EveryKeyAToolNames_IsClaimed()
    {
        await using var copy = await EditorPlaces.SinglePhotoAsync(editing: true, admin: true, more: OldFace.SwitchOn);
        var named = copy.Page.Elements
            .Where(e => e.Tag == "button")
            .Select(e => Regex.Match(e["title"], @"\(([A-Z])\)$"))
            .Where(m => m.Success)
            .Select(m => m.Groups[1].Value.ToLowerInvariant())
            .ToList();

        Assert.Contains("w", named);
        Assert.Contains("b", named);
        Assert.Empty(named.Except(copy.Keys));
    }

    [Fact]
    public async Task TheBordersKey_PicksItsTool()
    {
        await using var copy = await EditorPlaces.SinglePhotoAsync(editing: true, admin: true, more: OldFace.SwitchOn);
        await copy.KeyAsync("b");
        Assert.Contains("is-active", copy.Page.Button("Edit wall border")!["class"]);
    }
}
