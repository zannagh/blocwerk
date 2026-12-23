// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.State;

/// <summary>
/// The sets of one open hangboard page. Each is saved as it is stopped, one after the other; one that could not be saved
/// stays here and goes out again with the next set or at the end.
/// </summary>
public sealed class HangboardSets(ITrainingService training, ILogger logger)
{
    /// <summary>A shorter hang is a tap by mistake and does not count.</summary>
    public static readonly TimeSpan Shortest = TimeSpan.FromSeconds(1);

    // One save at a time: two first saves under one key would count as one, and discarding must not overtake a save.
    private readonly SemaphoreSlim turn = new(1, 1);
    private readonly List<TimeSpan> saved = [];
    private readonly List<HangboardSet> waiting = [];
    private bool sent;
    private int savedSets;
    private TimeSpan savedTime;

    /// <summary>The key of the saved session; null while nothing is saved.</summary>
    public Guid? Key { get; private set; }

    /// <summary>The time of each set stopped on this page, the ones not saved yet last.</summary>
    public IEnumerable<TimeSpan> Times => saved.Concat(waiting.Select(s => s.Duration));

    /// <summary>Sets of the session that this page did not see: from before a reload, or from another tab.</summary>
    public int EarlierSets => savedSets - saved.Count;

    /// <summary>The summed time of <see cref="EarlierSets"/>; their single times are not kept.</summary>
    public TimeSpan EarlierTime => savedTime - Sum(saved);

    /// <summary>How many sets are saved.</summary>
    public int Saved => savedSets;

    /// <summary>How many sets are not saved.</summary>
    public int Unsaved => waiting.Count;

    /// <summary>All sets.</summary>
    public int Count => savedSets + waiting.Count;

    /// <summary>The time of all sets.</summary>
    public TimeSpan Total => savedTime + Sum(waiting.Select(s => s.Duration));

    /// <summary>Whether a save is on its way.</summary>
    public bool Saving { get; private set; }

    /// <summary>A set of the last save could not go to the session it was meant for and started a new one.</summary>
    public bool StartedAnew { get; private set; }

    /// <summary>Goes on with a saved session after a reload.</summary>
    /// <param name="session">The session.</param>
    public void GoOnWith(HangboardSession session) => Take(session);

    /// <summary>Adds a finished hang and saves it, after any that wait already.</summary>
    /// <param name="duration">How long it was.</param>
    /// <param name="edgeSizeMm">The edge.</param>
    /// <param name="additionalWeightKg">The added weight.</param>
    /// <param name="at">When it was stopped.</param>
    /// <returns>When it is saved, or could not be.</returns>
    public async Task AddAsync(TimeSpan duration, int edgeSizeMm, double additionalWeightKg, DateTimeOffset at)
    {
        waiting.Add(new HangboardSet
        {
            Key = Guid.NewGuid(),
            FreshKey = Guid.NewGuid(),
            EdgeSizeMm = edgeSizeMm,
            AdditionalWeightKg = additionalWeightKg,
            Duration = duration,
            At = at,
        });
        await InTurnAsync(() =>
        {
            StartedAnew = false;
            return SaveWaitingAsync();
        });
    }

    /// <summary>Saves what waits and closes the session with its edge and weight.</summary>
    /// <param name="edgeSizeMm">The edge.</param>
    /// <param name="additionalWeightKg">The added weight.</param>
    /// <returns>Whether all of it is saved; if not, everything stays as it is, except when the session is gone.</returns>
    public async Task<HangboardFinish> FinishAsync(int edgeSizeMm, double additionalWeightKg)
    {
        var result = HangboardFinish.Failed;
        await InTurnAsync(async () =>
        {
            if (!await SaveWaitingAsync() || Key is not { } key)
            {
                return false;
            }

            if (await training.SetHangboardLoadAsync(key, edgeSizeMm, additionalWeightKg))
            {
                result = HangboardFinish.Done;
                return true;
            }

            Reset();
            result = HangboardFinish.Gone;
            return true;
        });
        return result;
    }

    /// <summary>Throws every set away, the saved ones too.</summary>
    /// <returns>False when that failed; everything is still there then.</returns>
    public Task<bool> DiscardAsync() => InTurnAsync(async () =>
    {
        // A set whose answer was lost may be saved under a key this page was never told.
        List<Guid> keys = Key is { } key ? [key] : [];
        if (sent && waiting.Count > 0)
        {
            keys.AddRange([waiting[0].Key, waiting[0].FreshKey]);
        }

        if (keys.Count > 0)
        {
            await training.DiscardHangboardSessionsAsync(keys.Distinct().ToList());
        }

        Reset();
        return true;
    });

    private static TimeSpan Sum(IEnumerable<TimeSpan> times) => times.Aggregate(TimeSpan.Zero, (sum, time) => sum + time);

    private async Task<bool> InTurnAsync(Func<Task<bool>> work)
    {
        await turn.WaitAsync();
        Saving = true;
        try
        {
            return await work();
        }
        catch (Exception ex)
        {
            // Whatever went wrong, the person's sets stay on the page and can be sent again.
            logger.LogWarning(ex, "A hangboard session could not be saved or discarded");
            return false;
        }
        finally
        {
            Saving = false;
            turn.Release();
        }
    }

    private async Task<bool> SaveWaitingAsync()
    {
        while (waiting.Count > 0)
        {
            if (!sent)
            {
                // Kept for a second try: with what the session held before, the server can tell whether the first arrived.
                waiting[0] = waiting[0] with { Key = Key ?? waiting[0].Key, SetsBefore = savedSets, DurationBefore = savedTime };
                sent = true;
            }

            var set = waiting[0];
            var session = await training.AddHangboardSetAsync(set);
            if (savedSets > 0 && session.ClientRequestId != Key)
            {
                StartedAnew = true;
                saved.Clear();
            }

            waiting.RemoveAt(0);
            sent = false;
            saved.Add(set.Duration);
            Take(session);
        }

        return true;
    }

    private void Take(HangboardSession session)
    {
        Key = session.ClientRequestId;
        savedSets = session.Sets;
        savedTime = session.Duration;
    }

    private void Reset()
    {
        Key = null;
        savedSets = 0;
        savedTime = TimeSpan.Zero;
        saved.Clear();
        waiting.Clear();
        sent = false;
        StartedAnew = false;
    }
}
