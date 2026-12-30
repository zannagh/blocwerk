// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Recognition.Live;
using Blocwerk.Core.Recognition.Pull;
using Blocwerk.Core.Tests.HoldColors;
using Blocwerk.Core.Tests.WallTraining;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.PullProposals;

/// <summary>The run after a new photo's holds are stored: what is asked, what is written, and what never goes wrong for the wall.</summary>
public sealed class PullProposerTests
{
    private static readonly byte[] Photo = HoldColorTestPhoto.BuildJpeg((0.5, 0.5, 0.05, HoldColorTestPhoto.Red));

    [Fact]
    public async Task EveryHold_GetsItsDirection_InGroups_WithoutMakingAnEditorsCopyStale()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var holds = await AddAsync(h, 20);
        var model = new FakeModel();
        using var live = new RecognitionPreviews().Begin(h.WallId);
        live.Detected([.. holds.Select(x => new Abstractions.DetectedHold(x.X, x.Y, 0.05, null, 0.9, 0.1, 0.08))], Photo);

        await RunAsync(h, model, holds, live);

        Assert.Equal([16, 4], model.Asked);
        await using var db = h.CreateContext();
        var stored = await db.Holds.AsNoTracking().Where(x => x.WallId == h.WallId).ToListAsync();
        Assert.All(stored, x => Assert.Equal((null, 7d, 0), (x.PullDx, x.ProposedPullCertainty, x.Revision)));

        // Straight down in pixels: 5 % of the longer side, as a share of the height.
        Assert.All(stored, x => Assert.Equal((0, 0.05 * 400 / 300), (x.ProposedPullDx!.Value, x.ProposedPullDy!.Value)));
        var seen = live.Read(0);
        Assert.Equal((RecognitionPreviewStage.Directing, 20, 20), (seen.Stage, seen.DirectionCount, seen.DirectedCount));
    }

    [Fact]
    public async Task AHoldThatWasWorkedOnMeanwhile_IsLeftAlone()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var holds = await AddAsync(h, 3);
        var model = new FakeModel
        {
            Meanwhile = () =>
            {
                using var db = h.CreateContext();
                db.Holds.Single(x => x.Id == holds[0].Id).SetPull(new ShapePoint { Dx = 0.03, Dy = 0 });
                db.Holds.Single(x => x.Id == holds[1].Id).X += 0.01;
                db.SaveChanges();
            },
        };

        await RunAsync(h, model, holds, null);

        await using var after = h.CreateContext();
        var stored = await after.Holds.AsNoTracking().ToDictionaryAsync(x => x.Id);
        Assert.Equal((0.03, null), (stored[holds[0].Id].PullDx, stored[holds[0].Id].ProposedPullDx));
        Assert.Null(stored[holds[1].Id].ProposedPullDx);
        Assert.NotNull(stored[holds[2].Id].ProposedPullDx);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithoutAModel_OrWithABrokenOne_NothingHappens(bool broken)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var holds = await AddAsync(h, 1);
        var model = new FakeModel { Ready = broken, Meanwhile = () => throw new InvalidOperationException("broken") };

        await RunAsync(h, model, holds, null);

        await using var db = h.CreateContext();
        Assert.Null((await db.Holds.AsNoTracking().SingleAsync(x => x.Id == holds[0].Id)).ProposedPullDx);
    }

    [Fact]
    public void FootholdsVolumesAndCircles_AreNotAsked()
    {
        var shape = TrainingLabelSamples.Square(0.03);
        Assert.NotNull(PullQuestion.For(new Hold { ShapePoints = shape }, 0));
        Assert.Null(PullQuestion.For(new Hold { ShapePoints = shape, Category = HoldCategory.Foot }, 0));
        Assert.Null(PullQuestion.For(new Hold { ShapePoints = shape, Color = "white" }, 0));
        Assert.Null(PullQuestion.For(new Hold(), 0));
    }

    private static async Task<List<Hold>> AddAsync(WallTestHarness h, int count)
    {
        List<Hold> holds =
        [
            .. Enumerable.Range(0, count).Select(i => new Hold
            {
                WallId = h.WallId, X = 0.1 + (0.04 * i), Y = 0.5, Radius = 0.03, ShapePoints = TrainingLabelSamples.Square(0.03),
            }),
        ];
        await using var db = h.CreateContext();
        db.Holds.AddRange(holds);
        await db.SaveChangesAsync();
        return holds;
    }

    private static Task RunAsync(WallTestHarness h, FakeModel model, List<Hold> holds, RecognitionPreviewRun? live) =>
        new PullProposer(model, NullLogger<PullProposer>.Instance).RunAsync(
            _ => Task.FromResult(h.CreateContext()), h.WallId, Photo, [.. holds.Select((x, i) => PullQuestion.For(x, i)!)], live, CancellationToken.None);

    private sealed class FakeModel : IPullDirectionModel
    {
        public List<int> Asked { get; } = [];

        public bool Ready { get; init; } = true;

        public Action? Meanwhile { get; init; }

        public bool IsReady() => Ready;

        public IReadOnlyList<PullEstimate> Estimate(byte[] patches, int count)
        {
            Asked.Add(count);
            Meanwhile?.Invoke();
            return [.. Enumerable.Repeat(new PullEstimate(0, 1, 7), count)];
        }
    }
}
