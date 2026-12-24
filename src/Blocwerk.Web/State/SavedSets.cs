// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.State;

/// <summary>
/// The sets of one open training page. Each is saved as it is finished, one after the other; one that could not be saved
/// stays here and goes out again with the next set or at the end.
/// </summary>
/// <typeparam name="TSession">The kind of session.</typeparam>
/// <typeparam name="TSet">Its sets.</typeparam>
public abstract class SavedSets<TSession, TSet>(ILogger logger)
    where TSession : class, ITrainingSession, new()
    where TSet : TrainingSet<TSession>
{
    // One save at a time: two first saves under one key would count as one, and discarding must not overtake a save.
    private readonly SemaphoreSlim turn = new(1, 1);
    private readonly List<long> saved = [];
    private readonly List<TSet> waiting = [];
    private bool sent;
    private int savedSets;
    private long savedAmount;

    /// <summary>The key of the saved session; null while nothing is saved.</summary>
    public Guid? Key { get; private set; }

    /// <summary>Sets of the session that this page did not see: from before a reload, or from another tab.</summary>
    public int EarlierSets => savedSets - saved.Count;

    /// <summary>How many sets are saved.</summary>
    public int Saved => savedSets;

    /// <summary>How many sets are not saved.</summary>
    public int Unsaved => waiting.Count;

    /// <summary>All sets.</summary>
    public int Count => savedSets + waiting.Count;

    /// <summary>Whether a save is on its way.</summary>
    public bool Saving { get; private set; }

    /// <summary>A set of the last save could not go to the session it was meant for and started a new one.</summary>
    public bool StartedAnew { get; private set; }

    /// <summary>The amount of each set finished on this page (<see cref="TrainingSet{TSession}.Amount"/>), the ones not saved yet last.</summary>
    protected IEnumerable<long> Amounts => saved.Concat(waiting.Select(s => s.Amount));

    /// <summary>The summed amount of <see cref="EarlierSets"/>; their single ones are not kept.</summary>
    protected long EarlierAmount => savedAmount - saved.Sum();

    /// <summary>The amount of all sets.</summary>
    protected long TotalAmount => savedAmount + waiting.Sum(s => s.Amount);

    /// <summary>Goes on with a saved session after a reload.</summary>
    /// <param name="session">The session.</param>
    public void GoOnWith(TSession session) => Take(session);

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
            await DeleteAsync(keys.Distinct().ToList());
        }

        Reset();
        return true;
    });

    /// <summary>Sends one set to the server.</summary>
    /// <param name="set">The set.</param>
    /// <returns>The session as saved.</returns>
    protected abstract Task<TSession> SendAsync(TSet set);

    /// <summary>Deletes the sessions with these keys.</summary>
    /// <param name="keys">The keys.</param>
    /// <returns>When they are gone.</returns>
    protected abstract Task DeleteAsync(IReadOnlyCollection<Guid> keys);

    /// <summary>The summed amount of a saved session.</summary>
    /// <param name="session">The session.</param>
    /// <returns>In the unit of the set's amount.</returns>
    protected abstract long AmountOf(TSession session);

    /// <summary>Adds a finished set and saves it, after any that wait already.</summary>
    /// <param name="set">The set.</param>
    /// <returns>When it is saved, or could not be.</returns>
    protected async Task AddAsync(TSet set)
    {
        waiting.Add(set);
        await InTurnAsync(() =>
        {
            StartedAnew = false;
            return SaveWaitingAsync();
        });
    }

    /// <summary>Saves what waits and closes the session.</summary>
    /// <param name="setLoad">Writes what holds for the whole session under its key; false when the session is gone.</param>
    /// <returns>Whether all of it is saved; if not, everything stays as it is, except when the session is gone.</returns>
    protected async Task<TrainingFinish> FinishAsync(Func<Guid, Task<bool>> setLoad)
    {
        var result = TrainingFinish.Failed;
        await InTurnAsync(async () =>
        {
            if (!await SaveWaitingAsync() || Key is not { } key)
            {
                return false;
            }

            if (await setLoad(key))
            {
                result = TrainingFinish.Done;
                return true;
            }

            Reset();
            result = TrainingFinish.Gone;
            return true;
        });
        return result;
    }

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
            logger.LogWarning(ex, "A training session could not be saved or discarded");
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
            if (sent)
            {
                waiting[0] = waiting[0] with { SentBefore = true };
            }
            else
            {
                // Kept for a second try: with what the session held before, the server can tell whether the first arrived.
                waiting[0] = waiting[0] with { Key = Key ?? waiting[0].Key, SetsBefore = savedSets, AmountBefore = savedAmount };
                sent = true;
            }

            var set = waiting[0];
            var session = await SendAsync(set);
            if (savedSets > 0 && session.ClientRequestId != Key)
            {
                StartedAnew = true;
                saved.Clear();
            }

            waiting.RemoveAt(0);
            sent = false;
            saved.Add(set.Amount);
            Take(session);
        }

        return true;
    }

    private void Take(TSession session)
    {
        Key = session.ClientRequestId;
        savedSets = session.Sets;
        savedAmount = AmountOf(session);
    }

    private void Reset()
    {
        Key = null;
        savedSets = 0;
        savedAmount = 0;
        saved.Clear();
        waiting.Clear();
        sent = false;
        StartedAnew = false;
    }
}
