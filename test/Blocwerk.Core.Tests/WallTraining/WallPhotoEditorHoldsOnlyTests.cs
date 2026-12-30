// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>The editor's holds-only switch: off for walls, and its keys follow the hidden buttons.</summary>
public sealed class WallPhotoEditorHoldsOnlyTests
{
    private static readonly MethodInfo ToolShortcut =
        typeof(WallPhotoEditor).GetMethod("TryToolShortcut", BindingFlags.Instance | BindingFlags.NonPublic)!;

    [Fact]
    public void ForAWall_TheSwitchIsOff()
    {
        var editor = new WallPhotoEditor();

        Assert.False(editor.HoldsOnly);
        Assert.False(editor.WithPull);
        Assert.Null(editor.MergeSplitOverride);
        Assert.Null(editor.FocusHoldId);
    }

    [Theory]
    [InlineData("w")]
    [InlineData("c")]
    [InlineData("x")]
    [InlineData("k")]
    [InlineData("j")]
    [InlineData("o")]
    public void HoldsOnly_TheKeysOfHiddenToolsDoNothing(string key)
    {
        var editor = new WallPhotoEditor { CanEdit = true, HoldsOnly = true };

        Assert.False((bool)ToolShortcut.Invoke(editor, [key])!);
    }
}
