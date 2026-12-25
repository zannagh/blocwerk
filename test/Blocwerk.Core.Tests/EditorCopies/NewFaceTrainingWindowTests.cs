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

    private static async Task DeleteTheFootAsync(PageCopy copy)
    {
        await copy.PressAsync("Edit the holds");
        await copy.KeyAsync("d");
        await copy.TapAsync(EditorWall.Foot);
        Assert.DoesNotContain(copy.Page.Elements, e => e["data-hold"] == EditorWall.Foot.ToString());
    }

    private static Task<PageCopy> OpenAsync(bool editable = true, TrainingSaveOutcome save = TrainingSaveOutcome.Saved)
    {
        var labels = new TrainingLabels
        {
            Holds = [.. EditorWall.Holds().Where(h => !h.IsVirtual).Take(4).Select(h => TrainingHoldMapper.ToLabel(h, null))],
        };
        var drafts = Substitute.For<ITrainingDraftService>();
        drafts.GetAsync(default).ReturnsForAnyArgs(new TrainingDraft(labels, 3, TrainingDetectionState.Done, null, editable, Unchecked: [EditorWall.Outline]));
        drafts.SaveAsync(default, default, null!).ReturnsForAnyArgs(new TrainingSaveResult(save, 4));
        return PageCopy.OpenAsync<TrainingLabelEditor>(
            _ => new Dictionary<string, object?> { [nameof(TrainingLabelEditor.ProjectId)] = EditorWall.WallId },
            services =>
            {
                NewFaceWindow.SwitchOn(services);
                services.AddSingleton(drafts)
                    .AddSingleton(new TrainingMergeSplitService(null!))
                    .AddSingleton(new CircuitEditFlush(new EditFlushHub(NullLogger<EditFlushHub>.Instance)));
            });
    }
}
