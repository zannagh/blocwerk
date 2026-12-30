// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>What the owner's list says became of a photo.</summary>
public sealed class TrainingStageTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task APhoto_GoesFromNotFinished_ToWaiting_ToWhatTheAdministratorDecided_ToTakenBack()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        Assert.Equal(TrainingPhotoStage.NotFinished, await StageAsync(s, id));

        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));
        Assert.Equal(TrainingPhotoStage.Waiting, await StageAsync(s, id));

        await DecideAsync(id, b => b.RejectedAt = DateTimeOffset.UtcNow);
        Assert.Equal(TrainingPhotoStage.NotUsed, await StageAsync(s, id));

        await DecideAsync(id, b => (b.ApprovedAt, b.RejectedAt) = (DateTimeOffset.UtcNow, null));
        Assert.Equal(TrainingPhotoStage.Approved, await StageAsync(s, id));

        await s.Bundles().WithdrawAsync(id);
        Assert.Equal(TrainingPhotoStage.TakenBack, await StageAsync(s, id));
    }

    [Theory]
    [InlineData(100, TrainingPhotoStage.Used)]
    [InlineData(5, TrainingPhotoStage.Approved)]        // the download left it out as blurred
    public async Task ADownloadedPhoto_IsUsed_UnlessItWasLeftOut(double sharpness, TrainingPhotoStage expected)
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));
        await DecideAsync(id, b => b.ApprovedAt = DateTimeOffset.UtcNow);
        await TakeAsync(id, sharpness);

        Assert.Equal(expected, await StageAsync(s, id));
    }

    [Fact]
    public async Task AnApprovedVersion_StaysWhatTheListSays_AndTheNoteTellsOfTheNewerOne()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));
        await DecideAsync(id, b => b.ApprovedAt = DateTimeOffset.UtcNow);
        await TakeAsync(id);
        Assert.Equal((TrainingPhotoStage.Used, TrainingPhotoNote.None), await SaidAsync(s, id));

        await s.Bundles().EditAgainAsync(id);
        Assert.Equal((TrainingPhotoStage.Used, TrainingPhotoNote.ChangesNotSent), await SaidAsync(s, id));

        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));
        Assert.Equal((TrainingPhotoStage.Used, TrainingPhotoNote.NewerWaits), await SaidAsync(s, id));

        await DecideAsync(id, b => b.RejectedAt = DateTimeOffset.UtcNow, version: 2);
        Assert.Equal((TrainingPhotoStage.Used, TrainingPhotoNote.NewerNotTaken), await SaidAsync(s, id));

        // The first one is kept out later as well: a download has it, the next ones do not.
        await DecideAsync(id, b => (b.ApprovedAt, b.RejectedAt) = (null, DateTimeOffset.UtcNow));
        Assert.Equal((TrainingPhotoStage.Used, TrainingPhotoNote.LeftOutNow), await SaidAsync(s, id));

        await s.Bundles().EditAgainAsync(id);
        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));
        Assert.Equal((TrainingPhotoStage.Used, TrainingPhotoNote.LeftOutNowNewerWaits), await SaidAsync(s, id));
    }

    [Fact]
    public async Task ThePhotoKeptOut_SaysWhy_UntilItIsOpenedAgain()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));
        await DecideAsync(id, b => (b.RejectedAt, b.RejectionReason) = (DateTimeOffset.UtcNow, TrainingRejectReason.PersonVisible));
        Assert.Equal(TrainingRejectReason.PersonVisible, (await s.Projects().ListAsync()).Single(p => p.Id == id).Reason);

        await s.Bundles().EditAgainAsync(id);
        Assert.Null((await s.Projects().ListAsync()).Single(p => p.Id == id).Reason);
    }

    [Fact]
    public async Task ANewerVersionKeptOut_LeavesTheApprovedOneApproved()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));
        await DecideAsync(id, b => b.ApprovedAt = DateTimeOffset.UtcNow);
        await s.Bundles().EditAgainAsync(id);
        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));
        await DecideAsync(id, b => b.RejectedAt = DateTimeOffset.UtcNow, version: 2);

        Assert.Equal((TrainingPhotoStage.Approved, TrainingPhotoNote.NewerNotTaken), await SaidAsync(s, id));
    }

    private static async Task<(TrainingPhotoStage? Stage, TrainingPhotoNote Note)> SaidAsync(TrainingScenario s, Guid id)
    {
        var item = (await s.Projects().ListAsync()).Single(p => p.Id == id);
        return (item.Stage, item.Note);
    }

    private async Task TakeAsync(Guid id, double sharpness = 100)
    {
        await using var db = h.CreateContext();
        (await db.TrainingProjects.FindAsync(id))!.Sharpness = sharpness;
        db.TrainingSplits.Add(new TrainingSplit { ProjectId = id, Split = "train", Group = "g", AssignedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
    }

    private static async Task<TrainingPhotoStage?> StageAsync(TrainingScenario s, Guid id) =>
        (await s.Projects().ListAsync()).Single(p => p.Id == id).Stage;

    private async Task DecideAsync(Guid projectId, Action<TrainingBundle> decide, int version = 1)
    {
        await using var db = h.CreateContext();
        decide(db.TrainingBundles.Single(b => b.ProjectId == projectId && b.Version == version));
        await db.SaveChangesAsync();
    }
}
