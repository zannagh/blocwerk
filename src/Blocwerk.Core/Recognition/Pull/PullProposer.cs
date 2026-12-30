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

    private const int GroupSize = 16;

    private const int GivesUpAfter = 3;

    /// <summary>The stored vector's length, as a share of the photo's longer side. Only the direction means something.</summary>
    private const double VectorLength = 0.05;

    /// <summary>Gets how long the live view waits for the next directions, the slot included; the rest is stored without it.</summary>
    internal TimeSpan ShownFor { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets how long it goes on without a new direction, the wait for the slot included. The wall's search counts as running until
    /// this is over, so a busy slot must not hold it for long; a run that moves may take as long as it needs.
    /// </summary>
    internal TimeSpan QuietFor { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Gets the clock <see cref="ShownFor"/> and <see cref="QuietFor"/> are measured on.</summary>
    internal TimeProvider Clock { get; init; } = TimeProvider.System;

    /// <summary>
    /// Suggests a direction for each of the holds. Never throws, except when the app stops. A group that fails (the slot is
    /// busy, the database is away) costs its own holds only; after some in a row, or too long without an answer, it gives up.
    /// Nothing asks again for the holds that are left: they stay without a suggestion.
    /// </summary>
    internal async Task RunAsync(
        Func<CancellationToken, Task<BlocwerkDbContext>> open,
        Guid wallId,
        byte[] photo,
        IReadOnlyList<PullQuestion> questions,
        RecognitionPreviewRun? live,
        CancellationToken ct)
    {
        if (questions.Count == 0)
        {
            return;
        }

        // The wall is stored: whoever watches is let go in time, also while the model loads or a group waits for the slot.
        await using var letGo = Clock.CreateTimer(_ => live?.LetGo(), null, ShownFor, Timeout.InfiniteTimeSpan);
        if (!await IsReadyAsync(wallId, ct))
        {
            return;
        }

        live?.Directing(questions.Count);
        var watch = Stopwatch.StartNew();
        void Show(IReadOnlyList<(int Number, ShapePoint Pull, double Certainty)> answers)
        {
            live?.Directed(answers);
            letGo.Change(ShownFor, Timeout.InfiniteTimeSpan);
        }

        var stored = await AskAsync(open, wallId, photo, questions, Show, ct);
        logger.LogInformation(
            "Pull directions suggested on wall {WallId}: {Stored} of {Holds} holds in {ElapsedMs} ms", wallId, stored, questions.Count, watch.ElapsedMilliseconds);
    }

    /// <summary>Asks and stores group by group; answers how many suggestions were stored.</summary>
    private async Task<int> AskAsync(
        Func<CancellationToken, Task<BlocwerkDbContext>> open,
        Guid wallId,
        byte[] photo,
        IReadOnlyList<PullQuestion> questions,
        Action<IReadOnlyList<(int Number, ShapePoint Pull, double Certainty)>> show,
        CancellationToken ct)
    {
        using var limit = new CancellationTokenSource(QuietFor, Clock);
        using var quiet = CancellationTokenSource.CreateLinkedTokenSource(ct, limit.Token);
        var pixels = new Lazy<PullPhoto?>(() => PullPhoto.TryOpen(photo));
        var (stored, failedInARow) = (0, 0);
        foreach (var group in questions.Chunk(GroupSize))
        {
            try
            {
                // Null: nobody can read the photo, so there is nothing to ask about the other groups either.
                if (await EstimateAsync(pixels, group, quiet.Token) is not { } estimates)
                {
                    break;
                }

                stored += await StoreAsync(open, wallId, pixels.Value!, group, estimates, ct);
                show([.. group.Zip(estimates, (q, e) => (q.Number, Vector(e, pixels.Value!), e.Certainty))]);
                failedInARow = 0;
                limit.CancelAfter(QuietFor);
            }
            catch (OperationCanceledException) when (limit.IsCancellationRequested && !ct.IsCancellationRequested)
            {
                logger.LogWarning("No new pull direction on wall {WallId} for {Quiet}; the rest get none", wallId, QuietFor);
                break;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Suggesting pull directions for {Holds} holds on wall {WallId} failed", group.Length, wallId);
                if (++failedInARow == GivesUpAfter)
                {
                    break;
                }
            }
        }

        return stored;
    }

    private async Task<bool> IsReadyAsync(Guid wallId, CancellationToken ct)
    {
        try
        {
            return await Task.Run(model.IsReady, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Such as a missing native library. The wall's holds are stored, and their search must not count as failed.
            logger.LogWarning(ex, "The pull direction model did not start; no directions for wall {WallId}", wallId);
            return false;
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

    /// <summary>The model's answers, or null when the photo cannot be read. The photo is decoded in the slot too: it is large.</summary>
    private Task<IReadOnlyList<PullEstimate>?> EstimateAsync(Lazy<PullPhoto?> pixels, PullQuestion[] group, CancellationToken ct)
    {
        IReadOnlyList<PullEstimate>? Estimate()
        {
            if (pixels.Value is not { } photo)
            {
                return null;
            }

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
