// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Controllers.WallTraining;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>
/// What the app's list, versions and check before sending say from contract 1.7.0 on. Which stage a photo has is
/// <see cref="TrainingStageTests"/>' matter; here it is that the app is told, and by which words.
/// </summary>
public sealed class MeWallTrainingStagesTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task TheList_SaysWhatBecameOfAPhoto_AndWhyItIsNotUsed()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        Assert.Equal(("NotFinished", null, null), await SaidAsync(s));

        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));
        Assert.Equal(("Waiting", null, null), await SaidAsync(s));

        await DecideAsync(b => (b.RejectedAt, b.RejectionReason) = (DateTimeOffset.UtcNow, TrainingRejectReason.PersonVisible));
        Assert.Equal(("NotUsed", null, "PersonVisible"), await SaidAsync(s));
        var version = Assert.Single(Answer<List<DeviceTrainingVersion>>(await Projects(s).Versions(id, default)));
        Assert.Equal((true, "PersonVisible"), (version.Rejected, version.Reason));

        await DecideAsync(b => (b.ApprovedAt, b.RejectedAt, b.RejectionReason) = (DateTimeOffset.UtcNow, null, null));
        await s.Bundles().EditAgainAsync(id);
        Assert.Equal(("Approved", "ChangesNotSent", null), await SaidAsync(s));
        Assert.Null(Assert.Single(Answer<List<DeviceTrainingVersion>>(await Projects(s).Versions(id, default))).Reason);
    }

    /// <summary>The app words these: a renamed member would be a broken contract that the description does not show.</summary>
    [Fact]
    public void TheWords_AreTheOnesTheApiDocumentsName()
    {
        Assert.Equal("NotFinished, Waiting, Approved, Used, NotUsed, TakenBack", Names<Core.WallTraining.TrainingPhotoStage>());
        Assert.Equal(
            "None, ChangesNotSent, NewerWaits, NewerNotTaken, LeftOutNow, LeftOutNowNewerWaits",
            Names<Core.WallTraining.TrainingPhotoNote>());
        Assert.Equal("Blurred, OutlinesDoNotFit, PersonVisible, RightsUnclear, NoClimbingWall", Names<TrainingRejectReason>());
    }

    [Fact]
    public async Task TheCheck_AnswersForTheWholeImageAsAsked_AndSavesNothing()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        var stamp = await s.StampAsync(id);

        var saved = Answer<DeviceTrainingCheck>(await Labels(s).Check(id, null, default));
        var without = Answer<DeviceTrainingCheck>(await Labels(s).Check(id, false, default));

        Assert.True(saved.CanConfirm);
        Assert.False(without.CanConfirm);
        Assert.True(without.Warnings.Count > saved.Warnings.Count);
        Assert.True((await s.Drafts().GetAsync(id))!.Labels.WholeImageChecked);
        Assert.Equal(stamp, await s.StampAsync(id));
    }

    [Fact]
    public async Task TheCheck_NamesNoRoomApartFromTheOtherBlocks()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.DetectedAsync();
        Assert.Null(Answer<DeviceTrainingCheck>(await Labels(s).Check(id, false, default)).NoRoom);

        s.Settings.Training.QuotaBytes = (await s.Projects().UsageAsync()).Bytes + 100;
        var full = Answer<DeviceTrainingCheck>(await Labels(s).Check(id, false, default));

        Assert.NotNull(full.NoRoom);
        Assert.Contains(full.NoRoom, full.Blocks);
        Assert.True(full.Blocks.Count > 1);
    }

    private static string Names<T>()
        where T : struct, Enum => string.Join(", ", Enum.GetNames<T>());

    private static async Task<(string? Stage, string? Note, string? Reason)> SaidAsync(TrainingScenario s)
    {
        var item = Assert.Single(Answer<DeviceTrainingOverview>(await Projects(s).Overview(default)).Projects);
        return (item.Stage, item.Note, item.Reason);
    }

    private async Task DecideAsync(Action<TrainingBundle> decide)
    {
        await using var db = h.CreateContext();
        decide(db.TrainingBundles.Single());
        await db.SaveChangesAsync();
    }

    private static T Answer<T>(IActionResult result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result).Value);

    private static ControllerContext App() =>
        new() { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } };

    private static MeWallTrainingController Projects(TrainingScenario s) =>
        new(s.Access(), s.Projects(), s.Bundles(), NullLogger<MeWallTrainingController>.Instance) { ControllerContext = App() };

    private static MeWallTrainingLabelsController Labels(TrainingScenario s) =>
        new(s.Drafts(), s.Bundles(), NullLogger<MeWallTrainingLabelsController>.Instance) { ControllerContext = App() };
}
