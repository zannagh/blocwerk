// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Discard in the hold editor brings every hold back as it was, not only its place and shape.</summary>
public sealed class WallPhotoEditorDiscardTests
{
    [Fact]
    public void Discard_BringsTheWholeHoldBack()
    {
        var hold = Suggested();
        var before = hold.Clone();
        var editor = new WallPhotoEditor { Holds = [hold], CanEdit = true };

        Edit(editor, hold, h => h.X = 0.9);
        Call(editor, "DiscardChanges");

        var after = Assert.Single(editor.Holds);
        Assert.Equal(before.X, after.X);
        Assert.Equal("blue", after.ProposedColor);
        Assert.True(after.IsVirtual);
        Assert.True(after.NeedsReview);
        Assert.Equal(before.KeptUnconfirmedGeneration, after.KeptUnconfirmedGeneration);
        Assert.Equal(before.Revision, after.Revision);
        Assert.Equal(before.WallPanelId, after.WallPanelId);
        Assert.Equal(before.FootprintMm, after.FootprintMm);
    }

    [Fact]
    public void ASuggestedColour_IsStillASuggestion_InTheSaveAfterADiscard()
    {
        // The hosts send HasProposedColor with every save. Without it the server takes the colour as a person's word.
        var sent = new List<WallPhotoEditor.BatchChanges>();
        var editor = new WallPhotoEditor
        {
            Holds = [Suggested()],
            CanEdit = true,
            OnBatchSave = new(null, (Action<WallPhotoEditor.BatchChanges>)sent.Add),
        };

        Edit(editor, editor.Holds[0], h => h.X = 0.9);
        Call(editor, "DiscardChanges");
        Edit(editor, editor.Holds[0], h => h.X = 0.6);
        Call(editor, "SaveChanges");

        var saved = Assert.Single(Assert.Single(sent).Updated);
        Assert.Equal(0.6, saved.X);
        Assert.Equal("blue", saved.Color);
        Assert.True(saved.HasProposedColor);
    }

    private static Hold Suggested() => new()
    {
        X = 0.5,
        Y = 0.5,
        Radius = 0.05,
        Color = "blue",
        ProposedColor = "blue",
        IsVirtual = true,
        NeedsReview = true,
        KeptUnconfirmedGeneration = 3,
        Revision = 7,
        WallPanelId = Guid.NewGuid(),
        FootprintMm = "[]",
    };

    /// <summary>One edit the way every tool makes it: the hold is tracked first, then changed in place.</summary>
    private static void Edit(WallPhotoEditor editor, Hold hold, Action<Hold> change)
    {
        Call(editor, "TrackUpdate", hold);
        change(hold);
    }

    private static void Call(WallPhotoEditor editor, string method, params object[] arguments)
    {
        var result = typeof(WallPhotoEditor)
            .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(editor, arguments);
        if (result is Task task)
        {
            task.GetAwaiter().GetResult();
        }
    }
}
