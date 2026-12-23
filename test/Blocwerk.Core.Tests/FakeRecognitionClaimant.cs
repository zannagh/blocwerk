// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Diagnostics;
using System.IO.Compression;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Recognition.Remote;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>A recognition runner played by the test: claims what the app queued and answers it, or never shows up.</summary>
internal sealed class FakeRecognitionClaimant(RecognitionFixture f, GpuRunner pod)
{
    public static async Task<FakeRecognitionClaimant> CreateAsync(RecognitionFixture f, string name = "pod") => new(f, await f.RunnerAsync(name));

    /// <summary>A fixture whose queue runs in <paramref name="mode"/>, waiters polling fast.</summary>
    public static Task<RecognitionFixture> FixtureAsync(WallTestHarness h, RecognitionMode mode) =>
        RecognitionFixture.CreateAsync(h, new RecognitionQueueOptions { Mode = mode, WaiterPoll = TimeSpan.FromMilliseconds(50) });

    /// <summary>The deployment's instance runner (the recognition pod), seen just now.</summary>
    public static async Task<FakeRecognitionClaimant> InstanceAsync(RecognitionFixture f)
    {
        var runner = await f.RunnerAsync("recognition-pod");
        await using var db = f.Harness.CreateContext();
        await db.GpuRunners.Where(r => r.Id == runner.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.Scope, RunnerScope.Instance));
        return new FakeRecognitionClaimant(f, runner);
    }

    public static RecognitionCaller Caller(RecognitionFixture f, ILogger<RecognitionCaller>? logger = null) =>
        new(f.Queue, logger ?? NullLogger<RecognitionCaller>.Instance);

    /// <summary>
    /// Waits until <paramref name="count"/> jobs are queued (none claimed yet); returns them oldest first. When they do not come,
    /// the error says which jobs there are and how <paramref name="call"/>, which should queue them, stands: too slow or gone wrong.
    /// </summary>
    public static async Task<List<RecognitionJob>> QueuedAsync(RecognitionFixture f, int count = 1, Task? call = null, TimeSpan? limit = null)
    {
        // Long: a busy machine needs seconds for the two small writes of a job.
        var patience = limit ?? TimeSpan.FromSeconds(30);
        var waited = Stopwatch.StartNew();
        while (true)
        {
            // A call that has ended queues nothing more: one last look, taken after its end.
            var late = waited.Elapsed >= patience || call is { IsCompleted: true };
            await using var db = f.Harness.CreateContext();
            var jobs = await db.RecognitionJobs.AsNoTracking().ToListAsync();
            var queued = jobs.Where(j => j.Status == GpuJobStatus.Queued).OrderBy(j => j.CreatedAt).ToList();
            if (queued.Count >= count)
            {
                return queued;
            }

            if (late)
            {
                throw new TimeoutException(
                    $"{queued.Count} of {count} recognition job(s) queued after {waited.Elapsed.TotalSeconds:0.0} s. {Describe(jobs)} {Describe(call)}");
            }

            await Task.Delay(20);
        }
    }

    /// <summary>Claims the next job as the queue offers it.</summary>
    public async Task<RecognitionJob> ClaimAsync()
    {
        await QueuedAsync(f);
        return await f.Queue.TryClaimAsync(pod, CancellationToken.None) ?? throw new InvalidOperationException("Nothing to claim.");
    }

    public Task<RunnerJobOutcome> CompleteAsync(RecognitionJob job, string resultJson) =>
        f.Queue.ResultAsync(pod, job.Id, resultJson, CancellationToken.None);

    public Task<RunnerJobOutcome> FailAsync(RecognitionJob job, string reason, bool retryable = false) =>
        f.Queue.FailAsync(pod, job.Id, new RunnerFailure(reason, retryable), CancellationToken.None);

    /// <summary>A <c>detect-holds@2</c> result for <c>p01.jpg</c> (100 × 100) with <paramref name="count"/> boxes in a row.</summary>
    public static string Boxes(int count)
    {
        var boxes = string.Join(',', Enumerable.Range(0, count).Select(i => $"[{45 - (i * 20)},45,{55 - (i * 20)},55,0.9,\"hold\"]"));
        return "{\"version\":1,\"photos\":{\"p01.jpg\":{\"width\":100,\"height\":100,\"boxes\":[" + boxes + "]}}}";
    }

    /// <summary>The queued detector over <paramref name="f"/>, the app's model being <paramref name="modelFile"/>.</summary>
    public static QueuedHoldDetectionService Detector(RecognitionFixture f, IHoldDetectionService inProcess, string modelFile)
    {
        var settings = new BlocwerkSettings();
        settings.HoldDetection.ModelPath = modelFile;
        var models = new RunnerHoldDetection(
            f.Runners.Queue, f.Runners.Files, f.Harness.RootContextFactory, settings, NullLogger<RunnerHoldDetection>.Instance, f.Clock);
        return new QueuedHoldDetectionService(inProcess, Caller(f), models, settings.HoldDetection);
    }

    /// <summary>The photo a <c>detect-holds@2</c> job carries as <c>p01.jpg</c>.</summary>
    public static byte[] PhotoOf(RecognitionFixture f, RecognitionJob job)
    {
        using var zip = ZipFile.OpenRead(f.Runners.Files.ResolvePhysicalPath(job.InputPath!)!);
        using var entry = zip.GetEntry("p01.jpg")!.Open();
        using var bytes = new MemoryStream();
        entry.CopyTo(bytes);
        return bytes.ToArray();
    }

    private static string Describe(List<RecognitionJob> jobs) => jobs.Count == 0
        ? "There are no jobs at all."
        : $"All jobs: {string.Join(", ", jobs.OrderBy(j => j.CreatedAt).Select(j => $"{j.Status}{(j.Error is { } error ? $" ({error})" : null)}"))}.";

    private static string Describe(Task? call) => call switch
    {
        null => "The wait was not told which call queues them.",
        { IsFaulted: true } => $"The call that queues them had failed: {call.Exception!.GetBaseException()}",
        { IsCompleted: true } => $"The call that queues them had already ended ({call.Status}).",
        _ => "The call that queues them was still running.",
    };
}
