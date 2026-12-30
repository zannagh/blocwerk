// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Blocwerk.Web.Components.Pages.WallTraining;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>Training labels, edited in the new editor's window over a page that only shows the photo.</summary>
public sealed class NewFaceTrainingWindowTests
{
    private readonly PressClock clock = new();
    private readonly List<Guid> said = [];

    [Fact]
    public async Task BeforeTheButton_ThePhotoHasNoTools_AndAfterItTheWindowHasSelect()
    {
        await using var copy = await OpenAsync();
        Assert.Empty(NewFaceWindow.OfClass(copy, "wall-tool"));
        Assert.Null(copy.Page.Button("Paint colour"));
        Assert.Empty(NewFaceWindow.OfClass(copy, "wall-phone"));

        await copy.PressAsync("Edit the holds");

        Assert.Single(NewFaceWindow.OfClass(copy, "wall-phone"));
        Assert.Equal("true", Assert.Single(copy.Page.Elements, e => e["data-group"] == "Select")["aria-pressed"]);
    }

    [Fact]
    public async Task TheWindow_OffersTheHoldsNotCheckedYet()
    {
        await using var copy = await OpenAsync();
        Assert.DoesNotContain(copy.Page.Elements, e => e.Tag == "label" && e.Text.StartsWith("Not checked yet", StringComparison.Ordinal));

        await copy.PressAsync("Edit the holds");

        var offered = Assert.Single(copy.Page.Elements, e => e.Tag == "label" && e.Text.StartsWith("Not checked yet", StringComparison.Ordinal));
        Assert.EndsWith(" 1", offered.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Right_OnTheCard_TakesTheHoldOffTheList_AndCanBeTakenBack_WithNothingToSave()
    {
        await using var copy = await OpenAsync();
        await copy.PressAsync("Edit the holds");
        await copy.TapAsync(EditorWall.Foot);
        Assert.Empty(NewFaceWindow.OfClass(copy, "wall-hold-suggested"));        // checked already: nothing to ask
        Assert.Null(copy.Page.Button("Changed"));                                // no wall: no update it could have changed with

        await copy.TapAsync(EditorWall.Outline);
        await copy.PressAsync("Right");

        Assert.Contains("Every hold was checked", Offered(copy).Text, StringComparison.Ordinal);
        Assert.Contains("This hold was said to be right.", Assert.Single(NewFaceWindow.OfClass(copy, "wall-hold-suggested")).Text, StringComparison.Ordinal);
        Assert.Empty(NewFaceWindow.OfClass(copy, "batch-bar"));

        // Also at once: it stands at the other end of the card, where the rest of a double tap does not land.
        await copy.PressAsync("Not sure after all");
        Assert.EndsWith(" 1", Offered(copy).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEditThatIsNotSaved_CannotBeSaidToBeRight()
    {
        await using var copy = await OpenAsync();
        await copy.PressAsync("Edit the holds");
        await copy.TapAsync(EditorWall.Outline);
        await copy.PressAsync("Foot");

        Assert.Contains("once it is saved", Assert.Single(NewFaceWindow.OfClass(copy, "wall-hold-suggested")).Text, StringComparison.Ordinal);
        Assert.Null(copy.Page.Button("Right"));
    }

    [Fact]
    public async Task ADoublePress_OnThePagesButton_IsOneAnswer()
    {
        await using var copy = await OpenAsync(uncheckedHolds: [EditorWall.Outline, EditorWall.Foot]);
        await copy.PressAsync("Next not checked");
        await copy.PressAsync("Right");
        await copy.PressAsync("Right");         // the next hold stands there now, unseen

        Assert.Single(said);
        Assert.Contains("was not counted", Assert.Single(NewFaceWindow.OfClass(copy, "save-message")).Text, StringComparison.Ordinal);
        clock.Advance(TimeSpan.FromSeconds(1));
        await copy.PressAsync("Right");
        Assert.Equal([EditorWall.Outline, EditorWall.Foot], said);
        Assert.Empty(NewFaceWindow.OfClass(copy, "save-message"));
    }

    [Fact]
    public async Task ADeletedHold_IsNotAskedAboutAnyMore_BeforeItIsSaved()
    {
        await using var copy = await OpenAsync();
        await copy.PressAsync("Edit the holds");
        await copy.KeyAsync("d");
        await copy.TapAsync(EditorWall.Outline);

        Assert.Contains("Every hold was checked", Offered(copy).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Done_WithNothingChanged_Closes()
    {
        await using var copy = await OpenAsync();
        await copy.PressAsync("Edit the holds");

        await copy.FireAsync("done", "click", p => NewFaceWindow.Leave(p, "Done"), new MouseEventArgs());

        Assert.Empty(NewFaceWindow.OfClass(copy, "wall-phone"));
        Assert.Empty(NewFaceWindow.OfClass(copy, "staged-actions"));
    }

    [Theory]
    [InlineData("Cancel", true)]
    [InlineData("Discard & leave", false)]
    public async Task Done_WithAChange_AsksFirst(string answer, bool stays)
    {
        await using var copy = await OpenAsync();
        await DeleteTheFootAsync(copy);

        var leaving = copy.BeginAsync("click", p => NewFaceWindow.Leave(p, "Done"), new MouseEventArgs());
        await copy.LookAsync("asked");
        Assert.Single(NewFaceWindow.OfClass(copy, "staged-actions"));
        await copy.FireAsync(answer, "click", p => p.Find("click", e => e.Tag == "button" && e.Text == answer), new MouseEventArgs());
        await leaving;
        await copy.LookAsync("answered");

        Assert.Empty(NewFaceWindow.OfClass(copy, "staged-actions"));
        Assert.Equal(stays ? 1 : 0, NewFaceWindow.OfClass(copy, "wall-phone").Count);
        Assert.Equal(!stays, copy.Page.Elements.Any(e => e["data-hold"] == EditorWall.Foot.ToString()));
    }

    [Fact]
    public async Task ASaveThatIsRefused_SaysSoOverTheEditor()
    {
        await using var copy = await OpenAsync(save: TrainingSaveOutcome.Stale);
        await DeleteTheFootAsync(copy);

        await copy.FireAsync("save", "click", p => p.Find("click", e => e["class"] == "wall-top-save"), new MouseEventArgs());

        var message = Assert.Single(NewFaceWindow.OfClass(copy, "save-message"));
        Assert.Contains("over-editor", message["class"].Split(' '));
        Assert.Contains(TrainingSaveFeedback.StaleMessage, message.Text, StringComparison.Ordinal);
        Assert.Single(NewFaceWindow.OfClass(copy, "wall-phone"));
    }

    [Fact]
    public async Task ADraftThatCannotBeChanged_HasNoButton()
    {
        await using var copy = await OpenAsync(editable: false);

        Assert.Null(copy.Page.Button("Edit the holds"));
        Assert.Empty(NewFaceWindow.OfClass(copy, "wall-phone"));
    }

    private static LiveElement Offered(PageCopy copy) =>
        Assert.Single(copy.Page.Elements, e => e.Tag == "label" && e.Text.StartsWith("Not checked yet", StringComparison.Ordinal));

    private static async Task DeleteTheFootAsync(PageCopy copy)
    {
        await copy.PressAsync("Edit the holds");
        await copy.KeyAsync("d");
        await copy.TapAsync(EditorWall.Foot);
        Assert.DoesNotContain(copy.Page.Elements, e => e["data-hold"] == EditorWall.Foot.ToString());
    }

    private Task<PageCopy> OpenAsync(bool editable = true, TrainingSaveOutcome save = TrainingSaveOutcome.Saved, IReadOnlyList<Guid>? uncheckedHolds = null)
    {
        var labels = new TrainingLabels
        {
            Holds = [.. EditorWall.Holds().Where(h => !h.IsVirtual).Take(4).Select(h => TrainingHoldMapper.ToLabel(h, null))],
        };
        var drafts = Substitute.For<ITrainingDraftService>();
        var draft = new TrainingDraft(labels, 3, TrainingDetectionState.Done, null, editable, Unchecked: uncheckedHolds ?? [EditorWall.Outline]);
        drafts.GetAsync(default).ReturnsForAnyArgs(_ => draft);
        drafts.SayRightAsync(default, default, default, default).ReturnsForAnyArgs(call =>
        {
            var (hold, right) = (call.ArgAt<Guid>(2), call.ArgAt<bool>(3));
            said.Add(hold);
            draft = draft with { Labels = TrainingDraftEdit.SayRight(draft.Labels, hold, right), Unchecked = right ? [.. draft.Unchecked!.Where(id => id != hold)] : [hold], Stamp = draft.Stamp + 1 };
            return new TrainingSaveResult(TrainingSaveOutcome.Saved, draft.Stamp);
        });
        drafts.SaveAsync(default, default, null!).ReturnsForAnyArgs(new TrainingSaveResult(save, 4));
        return PageCopy.OpenAsync<TrainingLabelEditor>(
            _ => new Dictionary<string, object?> { [nameof(TrainingLabelEditor.ProjectId)] = EditorWall.WallId, [nameof(TrainingLabelEditor.Clock)] = clock },
            services => services.AddSingleton(drafts)
                .AddSingleton(new TrainingMergeSplitService(null!))
                .AddSingleton(new CircuitEditFlush(new EditFlushHub(NullLogger<EditFlushHub>.Instance))));
    }
}
