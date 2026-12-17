// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Recognition.Remote;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>A recognition fixture, an instance runner with <c>processes</c> worker processes that were seen claiming, and the queued batch over them.</summary>
internal sealed class OutlineSplitSetup : IDisposable
{
    public required WallTestHarness Harness { get; init; }

    public required RecognitionFixture Fixture { get; init; }

    public required GpuRunner Row { get; init; }

    public required FakeRecognitionClaimant[] Pods { get; init; }

    public required QueuedHoldOutlineBatch Batch { get; init; }

    public required RecordingOutlineBatch InApp { get; init; }

    public static async Task<OutlineSplitSetup> CreateAsync(RecognitionMode mode, int processes)
    {
        var harness = new WallTestHarness();
        var fixture = await FakeRecognitionClaimant.FixtureAsync(harness, mode);
        var row = await InstanceProcesses.RunnerAsync(fixture);
        var claimants = fixture.UseClaimants();
        var pods = Enumerable.Range(0, processes).Select(i => InstanceProcesses.Process(row, $"process-{i}")).ToArray();
        foreach (var pod in pods)
        {
            claimants.Seen(pod);
        }

        var inApp = new RecordingOutlineBatch(new SessionHoldOutlineBatch(EnrichmentFakes.Outlines(), null));
        return new OutlineSplitSetup
        {
            Harness = harness,
            Fixture = fixture,
            Row = row,
            Pods = [.. pods.Select(p => new FakeRecognitionClaimant(fixture, p))],
            InApp = inApp,
            Batch = new QueuedHoldOutlineBatch(inApp, FakeRecognitionClaimant.Caller(fixture), NullLogger<QueuedHoldOutlineBatch>.Instance, claimants),
        };
    }

    /// <summary>A batch of another app process (a restart) that sees <paramref name="processes"/> worker processes.</summary>
    public QueuedHoldOutlineBatch BatchFor(int processes)
    {
        var claimants = new RecognitionClaimants(Fixture.Clock);
        foreach (var i in Enumerable.Range(0, processes))
        {
            claimants.Seen(InstanceProcesses.Process(Row, $"process-{i}"));
        }

        return new QueuedHoldOutlineBatch(InApp, FakeRecognitionClaimant.Caller(Fixture), NullLogger<QueuedHoldOutlineBatch>.Instance, claimants);
    }

    /// <summary>Completes <paramref name="job"/> the way the recognition worker answers it.</summary>
    public async Task ServeAsync(RecognitionJob job, FakeRecognitionClaimant pod)
    {
        var (request, photo) = FakeOutlineWorker.Read(Fixture, job);
        var seeds = request.GetProperty("seeds").EnumerateArray()
            .Select(e => new HoldSeed(
                e.GetProperty("x").GetDouble(), e.GetProperty("y").GetDouble(), e.GetProperty("radius").GetDouble(),
                e.GetProperty("boxWidth").GetDouble(), e.GetProperty("boxHeight").GetDouble()))
            .ToList();
        var outlined = await new SessionHoldOutlineBatch(EnrichmentFakes.Outlines(), null).OutlineAsync(photo, seeds, HoldOutlineBatchOptions.Jointly);
        await pod.CompleteAsync(job, FakeOutlineWorker.Result(outlined.Outlines));
    }

    public void Dispose()
    {
        Fixture.Dispose();
        Harness.Dispose();
    }
}
