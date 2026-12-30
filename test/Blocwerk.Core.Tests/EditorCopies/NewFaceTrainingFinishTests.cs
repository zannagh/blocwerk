// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Blocwerk.Web.Components.Pages.WallTraining;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>The Finish sheet of a training photo: what it asks for, what it saves, and in which order.</summary>
public sealed class NewFaceTrainingFinishTests
{
    private readonly ITrainingDraftService drafts = Substitute.For<ITrainingDraftService>();
    private readonly ITrainingProjectService projects = Substitute.For<ITrainingProjectService>();
    private readonly ITrainingBundleService bundles = Substitute.For<ITrainingBundleService>();
    private int stamp = 3;
    private IReadOnlyList<TrainingArea> areas = [];

    [Fact]
    public async Task Send_WaitsForEveryAnswer_ThenSavesTheSourceAndTheWholeImage_AndConfirms()
    {
        await using var copy = await OpenAsync();
        await copy.PressAsync("Finish this photo");
        Assert.True(IsBlocked(copy));
        Assert.Equal("Say whether every hold has an outline.", Missing(copy));

        await AnswerAsync(copy, "Yes, all of them");
        await AnswerAsync(copy, "No");
        Assert.Equal("Say who took the photo.", Missing(copy));
        await AnswerAsync(copy, "I did");
        Assert.False(IsBlocked(copy));
        await copy.PressAsync("Send for training");

        Received.InOrder(() =>
        {
            projects.SaveRightsAsync(EditorWall.WallId, Arg.Is<TrainingRights>(r => r.Source == TrainingSource.OwnPhoto && r.Accepted), Arg.Any<CancellationToken>());
            drafts.SaveAreasAsync(EditorWall.WallId, 3, Arg.Any<IReadOnlyList<TrainingArea>>(), true, Arg.Any<CancellationToken>());
            bundles.ConfirmAsync(EditorWall.WallId, 4, Arg.Any<CancellationToken>());
        });
        Assert.Empty(NewFaceWindow.OfClass(copy, "bw-modal"));
    }

    [Fact]
    public async Task APhotoFromTheFirstStatement_IsSentUnderTheOneTheSheetShows()
    {
        await using var copy = await OpenAsync(rights: new TrainingRights(TrainingSource.OwnPhoto, null, null, null, null, true) { StatementVersion = 1 });
        await copy.PressAsync("Finish this photo");
        Assert.Contains(TrainingStatement.Text, Assert.Single(NewFaceWindow.OfClass(copy, "statement")).Text, StringComparison.Ordinal);
        await AnswerAsync(copy, "Yes, all of them");
        await AnswerAsync(copy, "No");
        await projects.DidNotReceiveWithAnyArgs().SaveRightsAsync(default, null!);
        await copy.PressAsync("Send for training");

        await projects.Received(1).SaveRightsAsync(EditorWall.WallId, Arg.Is<TrainingRights>(r => r.Accepted && r.StatementVersion == TrainingStatement.Version), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task APersonInThePhoto_HasToBeMarkedFirst()
    {
        await using var copy = await OpenAsync();
        await copy.PressAsync("Finish this photo");
        await AnswerAsync(copy, "Yes, all of them");
        await AnswerAsync(copy, "Yes");
        await AnswerAsync(copy, "I did");

        Assert.True(IsBlocked(copy));
        await copy.PressAsync("Mark people");

        Assert.Empty(NewFaceWindow.OfClass(copy, "bw-modal"));
        Assert.Single(NewFaceWindow.OfClass(copy, "area-editor"));
    }

    [Fact]
    public async Task SomebodyElsesPhoto_NeedsAReason()
    {
        await using var copy = await OpenAsync();
        await copy.PressAsync("Finish this photo");
        await AnswerAsync(copy, "No, or not sure");
        await AnswerAsync(copy, "No");
        await AnswerAsync(copy, "Somebody else");
        Assert.True(IsBlocked(copy));

        await copy.SetAsync("permission", "change", e => e["aria-label"] == "Why may you share it?", nameof(TrainingSource.Permission));
        Assert.Equal("Say who gave you permission.", Missing(copy));
        await copy.SetAsync("who", "input", e => e.Tag == "textarea", "Ada");

        Assert.False(IsBlocked(copy));
    }

    [Fact]
    public async Task StatementReasonAndError_StandInTheRowOfTheButton()
    {
        bundles.ConfirmAsync(default, default).ThrowsAsyncForAnyArgs(new TrainingRefusedException("The photo is missing."));
        await using var copy = await OpenAsync();
        await copy.PressAsync("Finish this photo");
        var row = Assert.Single(NewFaceWindow.OfClass(copy, "bw-modal-actions"));
        Assert.Contains(TrainingStatement.Text, row.Text, StringComparison.Ordinal);
        Assert.Contains(Missing(copy), row.Text, StringComparison.Ordinal);

        await AnswerAllAsync(copy);
        await copy.PressAsync("Send for training");
        Assert.Contains("The photo is missing.", Assert.Single(NewFaceWindow.OfClass(copy, "bw-modal-actions")).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APhotoThatDoesNotFit_IsSaidWhenTheSheetOpens_AndCanBeSentOnceThereIsRoom()
    {
        bundles.CheckAsync(default, false, default).ReturnsForAnyArgs(new TrainingConfirmCheck(["No room."], [], 1, 1, 0, "No room."));
        await using var copy = await OpenAsync();
        await copy.PressAsync("Finish this photo");
        Assert.Equal("No room.", Assert.Single(NewFaceWindow.OfClass(copy, "error")).Text);

        await AnswerAllAsync(copy);
        await copy.PressAsync("Send for training");

        Assert.Empty(NewFaceWindow.OfClass(copy, "bw-modal"));
    }

    [Fact]
    public async Task LabelsSavedOnAnotherPage_AreLoadedFromTheSheet_AndLookedAtFirst()
    {
        await using var copy = await OpenAsync();
        await copy.PressAsync("Finish this photo");
        await AnswerAllAsync(copy);
        drafts.SaveAreasAsync(default, default, null!, default).ReturnsForAnyArgs(new TrainingSaveResult(TrainingSaveOutcome.Stale, 7));
        await copy.PressAsync("Send for training");
        Assert.Equal(TrainingSaveFeedback.StaleMessage, Assert.Single(NewFaceWindow.OfClass(copy, "error")).Text);
        Assert.True(IsBlocked(copy));

        await copy.PressAsync("Load the newest labels");
        Assert.Empty(NewFaceWindow.OfClass(copy, "bw-modal"));
        await copy.PressAsync("Finish this photo");
        Assert.Equal("Say whether every hold has an outline.", Missing(copy));
        await bundles.DidNotReceiveWithAnyArgs().ConfirmAsync(default, default);
    }

    [Fact]
    public async Task LabelsLoadedFromThePage_AskAgainWhetherEveryHoldHasAnOutline()
    {
        await using var copy = await OpenAsync();
        await copy.PressAsync("Finish this photo");
        await AnswerAllAsync(copy);
        await copy.PressAsync("Not yet");

        drafts.SayRightAsync(default, default, default, default).ReturnsForAnyArgs(new TrainingSaveResult(TrainingSaveOutcome.Stale, 7));
        await copy.PressAsync("Next not checked");
        await copy.PressAsync("Right");
        await copy.PressAsync("Load the newest labels");
        await copy.PressAsync("Finish this photo");

        Assert.Equal("Say whether every hold has an outline.", Missing(copy));
        Assert.True(IsBlocked(copy));
    }

    [Fact]
    public async Task WhileItIsSent_TheSheetStaysOpen()
    {
        var confirmed = new TaskCompletionSource<int>();
        bundles.ConfirmAsync(default, default).ReturnsForAnyArgs(confirmed.Task);
        await using var copy = await OpenAsync();
        await copy.PressAsync("Finish this photo");
        await AnswerAllAsync(copy);
        var sent = copy.BeginAsync("click", p => p.Button("Send for training"), new MouseEventArgs { Detail = 1 });
        await copy.LookAsync("sending");

        Assert.True(copy.Page.Button("Not yet")!.Attributes.ContainsKey("disabled"));
        await copy.FireAsync("Escape", "keydown", p => p.Elements.Single(e => e["role"] == "dialog"), new KeyboardEventArgs { Key = "Escape" });
        Assert.Single(NewFaceWindow.OfClass(copy, "finish"));
        confirmed.SetResult(1);
        await sent;
    }

    [Fact]
    public async Task WhatNobodyChecked_IsSaid_WhenNotEveryHoldHasAnOutline()
    {
        const string Unchecked = "1 detected hold(s) were not checked; they will not be used as labels.";
        bundles.CheckAsync(EditorWall.WallId, wholeImageChecked: false, Arg.Any<CancellationToken>()).Returns(new TrainingConfirmCheck([], [TrainingConfirmGates.Blurred, Unchecked], 4, 3, 0));
        await using var copy = await OpenAsync();
        await copy.PressAsync("Finish this photo");
        Assert.Equal(TrainingConfirmGates.Blurred, Assert.Single(NewFaceWindow.OfClass(copy, "warnings")).Text);

        await AnswerAsync(copy, "No, or not sure");
        Assert.Contains(Unchecked, Assert.Single(NewFaceWindow.OfClass(copy, "warnings")).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APersonMarkedAfterSayingNo_IsInThePhoto()
    {
        await using var copy = await OpenAsync();
        await copy.PressAsync("Finish this photo");
        await AnswerAllAsync(copy);
        await copy.PressAsync("Not yet");
        areas = [new TrainingArea { Kind = TrainingAreaKind.Ignore, Reason = TrainingIgnoreReason.Person, Points = [new(0.1, 0.1), new(0.2, 0.1), new(0.2, 0.2)] }];
        await copy.PressAsync("Areas");
        await copy.PressAsync("Holds");
        await copy.PressAsync("Finish this photo");

        Assert.Contains("One marked part is painted grey.", string.Join(' ', NewFaceWindow.OfClass(copy, "means").Select(e => e.Text)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARefusal_IsSaid_AlsoWhenTheLabelsCannotBeReadAfterIt()
    {
        await using var copy = await OpenAsync();
        await copy.PressAsync("Finish this photo");
        await AnswerAllAsync(copy);
        bundles.ConfirmAsync(default, default).ThrowsAsyncForAnyArgs(_ =>
        {
            drafts.GetAsync(default).ThrowsAsyncForAnyArgs(new InvalidOperationException("no database"));
            return new TrainingRefusedException("The photo is missing.");
        });
        await copy.PressAsync("Send for training");

        Assert.Equal("The photo is missing.", Assert.Single(NewFaceWindow.OfClass(copy, "error")).Text);
    }

    [Fact]
    public async Task APhotoWithoutHolds_CanBeSent()
    {
        await using var copy = await OpenAsync(holds: 0);
        await copy.PressAsync("Finish this photo");
        await AnswerAllAsync(copy);
        Assert.False(IsBlocked(copy));
    }

    [Fact]
    public async Task TheAnswers_AreStillThere_AfterNotYet()
    {
        await using var copy = await OpenAsync();
        await copy.PressAsync("Finish this photo");
        await AnswerAllAsync(copy);
        await copy.PressAsync("Not yet");
        await copy.PressAsync("Finish this photo");
        Assert.False(IsBlocked(copy));
    }

    [Fact]
    public async Task ARefusal_StaysOnTheSheet()
    {
        bundles.ConfirmAsync(default, default).ThrowsAsyncForAnyArgs(new TrainingRefusedException("The photo is missing."));
        await using var copy = await OpenAsync();
        await copy.PressAsync("Finish this photo");
        await AnswerAsync(copy, "Yes, all of them");
        await AnswerAsync(copy, "No");
        await AnswerAsync(copy, "I did");
        await copy.PressAsync("Send for training");

        Assert.Equal("The photo is missing.", Assert.Single(NewFaceWindow.OfClass(copy, "error")).Text);
        Assert.False(IsBlocked(copy));
    }

    private static async Task AnswerAllAsync(PageCopy copy)
    {
        await AnswerAsync(copy, "Yes, all of them");
        await AnswerAsync(copy, "No");
        await AnswerAsync(copy, "I did");
    }

    private static bool IsBlocked(PageCopy copy) => copy.Page.Button("Send for training")!.Attributes.ContainsKey("disabled");

    private static string Missing(PageCopy copy) => Assert.Single(NewFaceWindow.OfClass(copy, "missing")).Text;

    // The radio button in the label with this text; the page's elements come in the order they are written.
    private static Task AnswerAsync(PageCopy copy, string answer)
    {
        var labels = copy.Page.Elements.Where(e => e.Tag == "label" && e.Inner.Contains("type=\"radio\"", StringComparison.Ordinal)).ToList();
        var radios = copy.Page.Elements.Where(e => e.Tag == "input" && e["type"] == "radio" && e["name"].StartsWith("choice-", StringComparison.Ordinal)).ToList();
        var at = labels.Where(l => l.Inner.Contains("choice-", StringComparison.Ordinal)).ToList().FindIndex(l => l.Text == answer);
        return copy.SetAsync(answer, "change", e => ReferenceEquals(e, radios[at]), "on");
    }

    private Task<PageCopy> OpenAsync(int holds = 4, TrainingRights? rights = null)
    {
        var labels = new TrainingLabels
        {
            Holds = [.. EditorWall.Holds().Where(h => !h.IsVirtual).Take(holds).Select(h => TrainingHoldMapper.ToLabel(h, null))],
        };
        drafts.GetAsync(default).ReturnsForAnyArgs(_ => new TrainingDraft(labels with { Areas = [.. areas] }, stamp, TrainingDetectionState.Done, null, Editable: true, Unchecked: holds == 0 ? [] : [EditorWall.Outline]));
        drafts.SaveAreasAsync(default, default, null!, default).ReturnsForAnyArgs(_ => new TrainingSaveResult(TrainingSaveOutcome.Saved, ++stamp));
        projects.SaveRightsAsync(default, null!).ReturnsForAnyArgs(true);
        return PageCopy.OpenAsync<TrainingLabelEditor>(
            _ => new Dictionary<string, object?>
            {
                [nameof(TrainingLabelEditor.ProjectId)] = EditorWall.WallId,
                [nameof(TrainingLabelEditor.Rights)] = rights ?? new TrainingRights(TrainingSource.NotStated, null, null, null, null, false),
            },
            services => services.AddSingleton(drafts)
                .AddSingleton(projects)
                .AddSingleton(bundles)
                .AddSingleton(new TrainingMergeSplitService(null!))
                .AddSingleton(new CircuitEditFlush(new EditFlushHub(NullLogger<EditFlushHub>.Instance))));
    }
}
