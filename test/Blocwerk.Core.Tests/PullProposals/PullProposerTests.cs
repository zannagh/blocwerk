// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Recognition.Live;
using Blocwerk.Core.Recognition.Pull;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.HoldColors;
using Blocwerk.Core.Tests.Pulse;
using Blocwerk.Core.Tests.WallTraining;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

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

        Assert.Equal(broken ? 1 : 0, model.Asked.Count);
        await using var db = h.CreateContext();
        Assert.Null((await db.Holds.AsNoTracking().SingleAsync(x => x.Id == holds[0].Id)).ProposedPullDx);
    }

    [Theory]
    [InlineData(1, 5, 64)]
    [InlineData(9, 3, 0)]
    public async Task AGroupThatFails_CostsItsOwnHolds_AndAfterThreeInARowItGivesUp(int failures, int asked, int stored)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var holds = await AddAsync(h, 80);
        var left = failures;
        var model = new FakeModel { Meanwhile = () => _ = left-- > 0 ? throw new InvalidOperationException("busy") : 0 };

        await RunAsync(h, model, holds, null);

        Assert.Equal(asked, model.Asked.Count);
        await using var db = h.CreateContext();
        Assert.Equal(stored, await db.Holds.CountAsync(x => x.WallId == h.WallId && x.ProposedPullDx != null));
    }

    [Fact]
    public async Task WhoWatches_IsLetGoInTime_AlsoWhileAGroupTakesLong()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var holds = await AddAsync(h, 1);
        var previews = new RecognitionPreviews();
        using var live = previews.Begin(h.WallId);
        using var goOn = new ManualResetEventSlim();
        var model = new FakeModel { Meanwhile = () => goOn.Wait(TimeSpan.FromSeconds(30)) };

        var run = RunAsync(h, model, holds, live, TimeSpan.FromMilliseconds(50));
        while (previews.Read(h.WallId)!.Stage != RecognitionPreviewStage.Done)
        {
            Assert.False(run.IsCompleted);
            await Task.Delay(10);
        }

        Assert.True(previews.Read(h.WallId)!.DirectionsGoOn);
        goOn.Set();
        await run;
        await using var db = h.CreateContext();
        Assert.NotNull((await db.Holds.SingleAsync(x => x.Id == holds[0].Id)).ProposedPullDx);
    }

    [Theory]
    [InlineData(29, "Directing", 80, false)]
    [InlineData(30, "Done", 0, true)]
    public async Task WhoWatches_StaysAsLongAsDirectionsKeepComing(int secondsPerGroup, string stage, int seen, bool goesOn)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var holds = await AddAsync(h, 80);
        using var live = new RecognitionPreviews().Begin(h.WallId);
        live.Detected([.. holds.Select(x => new Abstractions.DetectedHold(x.X, x.Y, 0.05, null, 0.9, 0.1, 0.08))], Photo);
        var clock = new PulseTestClock();
        var model = new FakeModel { Meanwhile = () => clock.Advance(TimeSpan.FromSeconds(secondsPerGroup)) };
        await AskAsync(h, model, new BusyGate { Free = 5 }, holds, clock, live);

        var preview = live.Read(0);
        Assert.Equal((stage, 80, seen, goesOn), (preview.Stage.ToString(), preview.DirectionCount, preview.DirectedCount, preview.DirectionsGoOn));
        Assert.False(preview.WithoutDirections().DirectionsGoOn);
        await using var db = h.CreateContext();
        Assert.Equal(80, await db.Holds.CountAsync(x => x.ProposedPullDx != null));
    }

    [Fact]
    public async Task ASlotThatStaysBusy_EndsIt_AndWhatIsStoredStays()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var holds = await AddAsync(h, 40);
        using var live = new RecognitionPreviews().Begin(h.WallId);
        live.Detected([.. holds.Select(x => new Abstractions.DetectedHold(x.X, x.Y, 0.05, null, 0.9, 0.1, 0.08))], Photo);
        var gate = new BusyGate { Free = 1 };
        var clock = new PulseTestClock();

        var run = AskAsync(h, new FakeModel(), gate, holds, clock, live);
        await gate.Taken.Task.WaitAsync(TimeSpan.FromSeconds(60));
        clock.Advance(TimeSpan.FromSeconds(119));
        Assert.False(run.IsCompleted);
        clock.Advance(TimeSpan.FromSeconds(1));
        await run.WaitAsync(TimeSpan.FromSeconds(60));

        Assert.Equal(2, gate.Entered);
        await using var db = h.CreateContext();
        Assert.Equal((40, 16), (await db.Holds.CountAsync(), await db.Holds.CountAsync(x => x.ProposedPullDx != null)));
        var seen = live.Read(0);
        Assert.Equal((40, 16), (seen.DirectionCount, seen.DirectedCount));
    }

    [Fact]
    public async Task ALongRunThatMoves_GoesOn()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var holds = await AddAsync(h, 80);
        var clock = new PulseTestClock();
        var model = new FakeModel { Meanwhile = () => clock.Advance(TimeSpan.FromSeconds(90)) };

        await AskAsync(h, model, new BusyGate { Free = 5 }, holds, clock, null);

        await using var db = h.CreateContext();
        Assert.Equal(80, await db.Holds.CountAsync(x => x.ProposedPullDx != null));
    }

    [Fact]
    public async Task ThePhotoIsDecoded_AndTheModelAsked_InTheSlot()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var holds = await AddAsync(h, 20);
        var gate = new RecordingRecognitionGate();
        var inside = new List<int>();
        var model = new FakeModel { Meanwhile = () => inside.Add(gate.Inside) };
        await AskAsync(h, model, gate, holds, TimeProvider.System, null);

        Assert.Equal([1, 2], inside);
        Assert.Equal(["pull-directions", "pull-directions"], gate.Runs);
    }

    [Fact]
    public async Task ANewWallsFirstPhoto_GetsDirections_ForTheHoldsThatWereStored()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(0);
        h.HoldDetection.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<Abstractions.HoldDetectionParameters?>())
            .Returns([new Abstractions.DetectedHold(0.3, 0.5, 0.03, null, 0.9), new Abstractions.DetectedHold(0.7, 0.5, 0.03, null, 0.9)]);
        var enrichment = Substitute.For<IHoldEnrichmentService>();
        enrichment.EnrichAsync(Arg.Any<BlocwerkDbContext>(), Arg.Any<HoldEnrichmentRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            call.Arg<HoldEnrichmentRequest>().Holds[0].ShapePoints = TrainingLabelSamples.Square(0.03);
            return HoldEnrichmentSummary.None;
        });
        var previews = new RecognitionPreviews();
        var proposer = new PullProposer(new FakeModel(), NullLogger<PullProposer>.Instance);
        var worker = new WallService(h.DbContextFactory, h.CurrentUser, h.HoldDetection, h.ActivityLog,
            NullLogger<WallService>.Instance, holdEnrichment: enrichment, previews: previews, pullProposer: proposer);
        using var jobs = new HoldSearchJobs();
        using var provider = new ServiceCollection().AddSingleton<IWallService>(worker).BuildServiceProvider();
        var service = new WallService(h.DbContextFactory, h.CurrentUser, h.HoldDetection, h.ActivityLog,
            NullLogger<WallService>.Instance, searchJobs: jobs, scopeFactory: provider.GetRequiredService<IServiceScopeFactory>());
        var id = Guid.NewGuid();

        await service.CreateFromFormAsync(id, "Photo", null, 0, Photo, "image/jpeg", true, CancellationToken.None);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (jobs.Get(id)!.Active)
        {
            await Task.Delay(20, timeout.Token);
        }

        Assert.Equal("succeeded", jobs.Get(id)!.State);
        await using var db = h.CreateContext();
        var stored = await db.Holds.AsNoTracking().Where(x => x.WallId == id).OrderBy(x => x.X).ToListAsync();
        Assert.Equal([7d, null], stored.Select(x => x.ProposedPullCertainty));
        var seen = previews.Read(id)!;
        Assert.Equal((RecognitionPreviewStage.Done, 1, 1), (seen.Stage, seen.DirectionCount, seen.DirectedCount));
    }

    [Fact]
    public async Task ASwitchTurnedOnDuringTheDetection_StopsColoursAndDirections()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(0);
        h.HoldDetection.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<Abstractions.HoldDetectionParameters?>())
            .Returns(_ => FoundWhileSwitchingOnAsync(h));
        var enrichment = Substitute.For<IHoldEnrichmentService>();
        enrichment.EnrichAsync(Arg.Any<BlocwerkDbContext>(), Arg.Any<HoldEnrichmentRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            call.Arg<HoldEnrichmentRequest>().Holds[0].ShapePoints = TrainingLabelSamples.Square(0.03);
            return HoldEnrichmentSummary.None;
        });
        var previews = new RecognitionPreviews();
        var proposer = new PullProposer(new FakeModel(), NullLogger<PullProposer>.Instance);
        var worker = new WallService(h.DbContextFactory, h.CurrentUser, h.HoldDetection, h.ActivityLog,
            NullLogger<WallService>.Instance, holdEnrichment: enrichment, previews: previews, pullProposer: proposer);
        using var jobs = new HoldSearchJobs();
        using var provider = new ServiceCollection().AddSingleton<IWallService>(worker).BuildServiceProvider();
        var service = new WallService(h.DbContextFactory, h.CurrentUser, h.HoldDetection, h.ActivityLog,
            NullLogger<WallService>.Instance, searchJobs: jobs, scopeFactory: provider.GetRequiredService<IServiceScopeFactory>());
        var id = Guid.NewGuid();

        await service.CreateFromFormAsync(id, "Photo", null, 0, Photo, "image/jpeg", true, CancellationToken.None);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (jobs.Get(id)!.Active)
        {
            await Task.Delay(20, timeout.Token);
        }

        Assert.Equal("succeeded", jobs.Get(id)!.State);
        await using var db = h.CreateContext();
        var stored = await db.Holds.AsNoTracking().Where(x => x.WallId == id).OrderBy(x => x.X).ToListAsync();
        Assert.All(stored, x => Assert.Null(x.ProposedPullCertainty));
        Assert.Equal(0, previews.Read(id)!.DirectedCount);
    }

    private static async Task<List<Abstractions.DetectedHold>> FoundWhileSwitchingOnAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        await db.Walls.IgnoreQueryFilters().ExecuteUpdateAsync(s => s.SetProperty(w => w.OnlyOwnRunners, true));
        return [new Abstractions.DetectedHold(0.3, 0.5, 0.03, null, 0.9), new Abstractions.DetectedHold(0.7, 0.5, 0.03, null, 0.9)];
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
                WallId = h.WallId, X = 0.1 + (0.01 * i), Y = 0.5, Radius = 0.03, ShapePoints = TrainingLabelSamples.Square(0.03),
            }),
        ];
        await using var db = h.CreateContext();
        db.Holds.AddRange(holds);
        await db.SaveChangesAsync();
        return holds;
    }

    private static Task RunAsync(WallTestHarness h, FakeModel model, List<Hold> holds, RecognitionPreviewRun? live, TimeSpan? shownFor = null) =>
        new PullProposer(model, NullLogger<PullProposer>.Instance) { ShownFor = shownFor ?? TimeSpan.FromMinutes(1) }.RunAsync(
            _ => Task.FromResult(h.CreateContext()), h.WallId, Photo, [.. holds.Select((x, i) => PullQuestion.For(x, i)!)], live, CancellationToken.None);

    private static Task AskAsync(
        WallTestHarness h, FakeModel model, IImageRecognitionGate gate, List<Hold> holds, TimeProvider clock, RecognitionPreviewRun? live) =>
        new PullProposer(model, NullLogger<PullProposer>.Instance, gate) { Clock = clock }.RunAsync(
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
