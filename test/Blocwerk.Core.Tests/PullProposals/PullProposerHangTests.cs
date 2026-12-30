// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition.Live;
using Blocwerk.Core.Recognition.Pull;
using Blocwerk.Core.Tests.HoldColors;
using Blocwerk.Core.Tests.Pulse;
using Blocwerk.Core.Tests.WallTraining;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.PullProposals;

/// <summary>A pull direction model that hangs: the wall's page has no way past the live view, so that must end by itself.</summary>
public sealed class PullProposerHangTests
{
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(60);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(2, 16)]
    public async Task WhoWatches_IsLetGo_ThirtySecondsAfterTheLastSignOfTheModel(int hangsAtCall, int seen)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var holds = Enumerable.Range(0, 20).Select(i => new Hold
        {
            WallId = h.WallId, X = 0.1 + (0.01 * i), Y = 0.5, Radius = 0.03, ShapePoints = TrainingLabelSamples.Square(0.03),
        }).ToList();
        await using (var db = h.CreateContext())
        {
            db.Holds.AddRange(holds);
            await db.SaveChangesAsync();
        }

        var photo = HoldColorTestPhoto.BuildJpeg((0.5, 0.5, 0.05, HoldColorTestPhoto.Red));
        using var live = new RecognitionPreviews().Begin(h.WallId);
        live.Detected([.. holds.Select(x => new DetectedHold(x.X, x.Y, 0.05, null, 0.9, 0.1, 0.08))], photo);
        live.Saving();
        var clock = new PulseTestClock();
        using var model = new HangingModel(hangsAtCall);

        var run = Task.Run(() => new PullProposer(model, NullLogger<PullProposer>.Instance) { Clock = clock }.RunAsync(
            _ => Task.FromResult(h.CreateContext()), h.WallId, photo, [.. holds.Select((x, i) => PullQuestion.For(x, i)!)], live, CancellationToken.None));
        await model.Hangs.WaitAsync(Soon);
        clock.Advance(TimeSpan.FromSeconds(29));
        Assert.NotEqual(RecognitionPreviewStage.Done, live.Read(0).Stage);
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal((RecognitionPreviewStage.Done, seen), (live.Read(0).Stage, live.Read(0).DirectedCount));

        // What comes later is stored all the same.
        model.GoOn();
        await run.WaitAsync(Soon);
        await using var after = h.CreateContext();
        Assert.Equal(20, await after.Holds.CountAsync(x => x.ProposedPullDx != null));
    }

    /// <summary>Call 0 loads the model, the others are its groups.</summary>
    private sealed class HangingModel(int at) : IPullDirectionModel, IDisposable
    {
        private readonly TaskCompletionSource hangs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ManualResetEventSlim goOn = new();
        private int calls;

        public Task Hangs => hangs.Task;

        public void GoOn() => goOn.Set();

        public void Dispose() => goOn.Dispose();

        public bool IsReady()
        {
            Call();
            return true;
        }

        public IReadOnlyList<PullEstimate> Estimate(byte[] patches, int count)
        {
            Call();
            return [.. Enumerable.Repeat(new PullEstimate(0, 1, 7), count)];
        }

        private void Call()
        {
            if (calls++ == at)
            {
                hangs.SetResult();
                goOn.Wait(Soon);
            }
        }
    }
}
