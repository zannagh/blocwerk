// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Blocwerk.Web.Components.Pages.WallTraining;
using Blocwerk.Web.State;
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

    private Task<PageCopy> OpenAsync()
    {
        var labels = new TrainingLabels
        {
            Holds = [.. EditorWall.Holds().Where(h => !h.IsVirtual).Take(4).Select(h => TrainingHoldMapper.ToLabel(h, null))],
        };
        drafts.GetAsync(default).ReturnsForAnyArgs(new TrainingDraft(labels, 3, TrainingDetectionState.Done, null, Editable: true, Unchecked: [EditorWall.Outline]));
        drafts.SaveAreasAsync(default, default, null!, default).ReturnsForAnyArgs(new TrainingSaveResult(TrainingSaveOutcome.Saved, 4));
        projects.SaveRightsAsync(default, null!).ReturnsForAnyArgs(true);
        return PageCopy.OpenAsync<TrainingLabelEditor>(
            _ => new Dictionary<string, object?> { [nameof(TrainingLabelEditor.ProjectId)] = EditorWall.WallId },
            services => services.AddSingleton(drafts)
                .AddSingleton(projects)
                .AddSingleton(bundles)
                .AddSingleton(new TrainingMergeSplitService(null!))
                .AddSingleton(new CircuitEditFlush(new EditFlushHub(NullLogger<EditFlushHub>.Instance))));
    }
}
