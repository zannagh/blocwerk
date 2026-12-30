// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Diagnostics;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Recognition.Live;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Recognition.Pull;

/// <summary>
/// Suggests pull directions for the holds of a new photo, after they are stored: the wall is ready without waiting, and nothing
/// that goes wrong here costs a hold. In groups, each taking the recognition slot and giving it back, so that nobody's
/// detection waits behind a whole wall.
/// </summary>
public sealed class PullProposer(IPullDirectionModel model, ILogger<PullProposer> logger, IImageRecognitionGate? gate = null)
{
    /// <summary>The feed label of a group's save.</summary>
    public const string FeedLabel = "pull-proposals";

    /// <summary>How long the live view waits for directions; the rest is stored without it.</summary>
    public static readonly TimeSpan ShownFor = TimeSpan.FromSeconds(60);

    private const int GroupSize = 16;

    /// <summary>The stored vector's length, as a share of the photo's longer side. Only the direction means something.</summary>
    private const double VectorLength = 0.05;

    /// <summary>Suggests a direction for each of the holds. Never throws, except when the app stops.</summary>
    internal async Task RunAsync(
        Func<CancellationToken, Task<BlocwerkDbContext>> open,
        Guid wallId,
        byte[] photo,
        IReadOnlyList<PullQuestion> questions,
        RecognitionPreviewRun? live,
        CancellationToken ct)
    {
        try
        {
            if (questions.Count == 0 || !await Task.Run(model.IsReady, ct) || await Task.Run(() => PullPhoto.TryOpen(photo), ct) is not { } pixels)
            {
                return;
            }

            live?.Directing(questions.Count);
            var watch = Stopwatch.StartNew();
            var stored = 0;
            foreach (var group in questions.Chunk(GroupSize))
            {
                var estimates = await EstimateAsync(pixels, group, ct);
                stored += await StoreAsync(open, wallId, pixels, group, estimates, ct);
                live?.Directed([.. group.Zip(estimates, (q, e) => (q.Number, Vector(e, pixels), e.Certainty))]);
                if (watch.Elapsed > ShownFor)
                {
                    live?.Done();
                }
            }

            logger.LogInformation(
                "Pull directions suggested on wall {WallId}: {Stored} of {Holds} holds in {ElapsedMs} ms", wallId, stored, questions.Count, watch.ElapsedMilliseconds);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Suggesting pull directions on wall {WallId} stopped", wallId);
        }
    }

    private static ShapePoint Vector(PullEstimate estimate, PullPhoto photo)
    {
        var length = VectorLength * Math.Max(photo.Width, photo.Height);
        return new ShapePoint { Dx = estimate.X * length / photo.Width, Dy = estimate.Y * length / photo.Height };
    }

    private static async Task<int> StoreAsync(
        Func<CancellationToken, Task<BlocwerkDbContext>> open, Guid wallId, PullPhoto photo, PullQuestion[] group, IReadOnlyList<PullEstimate> estimates, CancellationToken ct)
    {
        await using var db = await open(ct);
        var ids = group.Select(q => q.HoldId).ToList();
        var holds = await db.Holds.Where(h => ids.Contains(h.Id)).ToDictionaryAsync(h => h.Id, ct);
        var stored = 0;
        foreach (var (question, estimate) in group.Zip(estimates))
        {
            // Somebody may have worked on the hold meanwhile: the answer is for the outline that was asked about.
            if (holds.TryGetValue(question.HoldId, out var hold) && SameOutline(hold, question) && hold.ProposePull(Vector(estimate, photo), estimate.Certainty))
            {
                stored++;
            }
        }

        using var feed = FeedScope.Begin(wallId, FeedLabel);
        await db.SaveChangesAsync(ct);
        return stored;
    }

    private static bool SameOutline(Hold hold, PullQuestion question) =>
        hold.X == question.X && hold.Y == question.Y && hold.ShapePoints is { } now
        && now.Select(p => (p.Dx, p.Dy)).SequenceEqual(question.Shape.Select(p => (p.Dx, p.Dy)));

    private Task<IReadOnlyList<PullEstimate>> EstimateAsync(PullPhoto photo, PullQuestion[] group, CancellationToken ct)
    {
        IReadOnlyList<PullEstimate> Estimate()
        {
            var patches = new byte[group.Length * PullPatch.Length];
            for (var i = 0; i < group.Length; i++)
            {
                var hold = group[i];
                (double X, double Y) At(ShapePoint p) => ((hold.X + p.Dx) * photo.Width, (hold.Y + p.Dy) * photo.Height);
                PullPatch.Cut(
                    photo,
                    [.. hold.Shape.Select(At)],
                    [.. (hold.Holes ?? []).Select(ring => (IReadOnlyList<(double X, double Y)>)[.. ring.Select(At)])],
                    patches.AsSpan(i * PullPatch.Length, PullPatch.Length));
            }

            return model.Estimate(patches, group.Length);
        }

        return gate is { Enabled: true }
            ? gate.RunAsync("pull-directions", () => Task.Run(Estimate, ct), ct)
            : Task.Run(Estimate, ct);
    }
}
