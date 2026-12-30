// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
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
        await using (var db = h.CreateContext())
        {
            (await db.TrainingProjects.FindAsync(id))!.Sharpness = sharpness;
            db.TrainingSplits.Add(new TrainingSplit { ProjectId = id, Split = "train", Group = "g", AssignedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }

        Assert.Equal(expected, await StageAsync(s, id));
    }

    private static async Task<TrainingPhotoStage?> StageAsync(TrainingScenario s, Guid id) =>
        (await s.Projects().ListAsync()).Single(p => p.Id == id).Stage;

    private async Task DecideAsync(Guid projectId, Action<TrainingBundle> decide)
    {
        await using var db = h.CreateContext();
        decide(db.TrainingBundles.Single(b => b.ProjectId == projectId));
        await db.SaveChangesAsync();
    }
}
