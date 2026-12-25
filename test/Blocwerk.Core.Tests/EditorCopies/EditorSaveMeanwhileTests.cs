// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// What is changed while a save is under way stays on the photo and is sent by the next save, whether the page keeps the
/// editor's holds (a wall with one photo) or reads them again (a panel).
/// </summary>
public sealed class EditorSaveMeanwhileTests : EditorCopyTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AHoldThatWasNotInTheSave(bool readAgain)
    {
        await using var page = await SlowSave.OpenAsync();
        await page.MoveAsync(EditorWall.Foot);
        await page.BeginAsync();
        await page.MoveAsync(EditorWall.Circle);
        await page.EndAsync(readAgain);

        Assert.Equal(0.14, page.Shown(EditorWall.Circle).X, 6);
        Assert.Equal([EditorWall.Circle], page.Editor.EditLists.Updated);
        Assert.Equal(0.14, Assert.Single((await page.SaveAsync()).Updated).X, 6);
        Assert.False(page.Editor.HasUnsavedChanges);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AHoldThatIsBeingSaved(bool readAgain)
    {
        await using var page = await SlowSave.OpenAsync();
        await page.MoveAsync(EditorWall.Foot);
        await page.BeginAsync();
        await page.MoveAsync(EditorWall.Foot);
        await page.EndAsync(readAgain);

        Assert.Equal(0.32, Assert.Single(page.Sent[0].Updated).X, 6);
        Assert.Equal(0.34, page.Shown(EditorWall.Foot).X, 6);
        Assert.Equal([EditorWall.Foot], page.Editor.EditLists.Updated);
        Assert.Equal(0.34, Assert.Single((await page.SaveAsync()).Updated).X, 6);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ANewHoldAndADeletedOne(bool readAgain)
    {
        await using var page = await SlowSave.OpenAsync();
        await page.MoveAsync(EditorWall.Foot);
        await page.BeginAsync();
        var added = await page.AddAsync();
        await page.InvokeAsync("DeleteHold", EditorWall.Circle);
        await page.EndAsync(readAgain);

        Assert.Same(added, page.Shown(added.Id));
        Assert.DoesNotContain(page.Editor.Holds, h => h.Id == EditorWall.Circle);
        var next = await page.SaveAsync();
        Assert.Equal(added.X, Assert.Single(next.Added).X);
        Assert.Equal([EditorWall.Circle], next.Deleted);
        Assert.Empty(next.Updated);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ANewHoldThatIsBeingSaved_MovedAgain(bool readAgain)
    {
        await using var page = await SlowSave.OpenAsync();
        var added = await page.AddAsync();
        await page.BeginAsync();
        await page.MoveAsync(added.Id);
        var there = added.X;
        await page.EndAsync(readAgain);

        Assert.NotEqual(there, page.Sent[0].Added[0].X);
        Assert.Equal(there, page.Shown(added.Id).X);
        var next = await page.SaveAsync();
        Assert.Empty(next.Added);      // it is there already: only its place is to be saved
        Assert.Equal((added.Id, there), (Assert.Single(next.Updated).Id, next.Updated[0].X));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ANewHoldThatIsBeingSaved_Deleted(bool readAgain)
    {
        await using var page = await SlowSave.OpenAsync();
        var added = await page.AddAsync();
        await page.BeginAsync();
        await page.InvokeAsync("DeleteHold", added.Id);
        await page.EndAsync(readAgain);

        Assert.DoesNotContain(page.Editor.Holds, h => h.Id == added.Id);
        Assert.Equal([added.Id], (await page.SaveAsync()).Deleted);      // under the id it was saved with
        Assert.False(page.Editor.HasUnsavedChanges);
    }

    [Fact]
    public async Task AnOutlineTakenAway_IsErasedByTheNextSave()
    {
        await using var page = await SlowSave.OpenAsync();
        await page.MoveAsync(EditorWall.Outline);
        await page.BeginAsync();
        await page.InvokeAsync("ResetShapeToCircle", page.Shown(EditorWall.Outline));
        await page.EndAsync();

        Assert.Null(page.Shown(EditorWall.Outline).ShapePoints);
        Assert.Equal([EditorWall.Outline], (await page.SaveAsync()).ResetToCircle);
    }

    [Fact]
    public async Task AHoldTheSaveCouldNotTake_ChangedAgain()
    {
        await using var page = await SlowSave.OpenAsync();
        page.Outcome = new HoldBatchOutcome();
        page.Outcome.NotUpdated.Add(EditorWall.Foot);
        await page.MoveAsync(EditorWall.Foot);
        await page.BeginAsync();
        await page.MoveAsync(EditorWall.Foot);
        await page.EndAsync();
        Assert.Equal(0.34, page.Shown(EditorWall.Foot).X, 6);
        Assert.Equal([EditorWall.Foot], page.Editor.EditLists.Updated);

        await page.InvokeAsync("DiscardChanges");

        Assert.Equal(0.3, page.Shown(EditorWall.Foot).X, 6);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DiscardAfterwardsGoesBackToWhatWasSaved(bool readAgain)
    {
        await using var page = await SlowSave.OpenAsync();
        await page.MoveAsync(EditorWall.Foot);
        await page.BeginAsync();
        Assert.False(page.CanPress("Discard"));
        await page.InvokeAsync("DiscardChanges");      // what is on its way cannot be taken back
        Assert.True(page.Editor.HasUnsavedChanges);
        await page.MoveAsync(EditorWall.Foot);
        await page.InvokeAsync("DeleteHold", EditorWall.Circle);
        await page.EndAsync(readAgain);

        await page.InvokeAsync("DiscardChanges");

        Assert.Equal(0.32, page.Shown(EditorWall.Foot).X, 6);
        Assert.Equal(0.12, page.Shown(EditorWall.Circle).X, 6);
        Assert.False(page.Editor.HasUnsavedChanges);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ANewHoldThatWasSavedInPartOnly_GoesBackToWhatWasSent(bool readAgain)
    {
        await using var page = await SlowSave.OpenAsync();
        page.NewHoldsStayUnfinished = true;
        var added = await page.AddAsync();
        var sent = added.X;
        await page.BeginAsync();
        await page.MoveAsync(added.Id);
        await page.EndAsync(readAgain);
        Assert.Equal([added.Id], page.Editor.EditLists.Updated);
        Assert.NotEqual(sent, page.Shown(added.Id).X);

        await page.InvokeAsync("DiscardChanges");

        Assert.Equal(sent, page.Shown(added.Id).X);
    }

    [Fact]
    public async Task AnotherPanelByThen_IsLeftAlone()
    {
        await using var page = await SlowSave.OpenAsync();
        await page.MoveAsync(EditorWall.Foot);
        await page.BeginAsync();
        await page.MoveAsync(EditorWall.Foot);
        await page.GiveAsync(EditorWall.NextPanel, EditorWall.Holds());
        await page.EndAsync(readAgain: false);

        Assert.Equal(0.3, page.Shown(EditorWall.Foot).X, 6);
        Assert.False(page.Editor.HasUnsavedChanges);
    }
}
