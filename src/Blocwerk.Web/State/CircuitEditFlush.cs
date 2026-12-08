// <copyright file="CircuitEditFlush.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Web.State;

/// <summary>
/// Per-circuit list of "persist your unsaved state now" handlers, one per open editor, run by <see cref="EditFlushHub"/>
/// right before a deploy recreates the container, whether or not the editor's lease still holds the deploy gate.
/// </summary>
/// <remarks>
/// <para>A handler runs on its component's own dispatcher (the <c>dispatch</c> passed to <see cref="Register"/> is the
/// component's <c>InvokeAsync</c>), so it sees the circuit's scoped services exactly as a click would: the current user
/// is whoever the circuit's auth cookie says, which is how a kiosk acting as a member gets the member's draft. No user
/// id is ever passed in.</para>
/// <para><b>A disconnected circuit is still flushed.</b> The editor's state lives on the server; a circuit whose browser
/// is away (a locked phone) is retained for <see cref="EditActivityPolicy.DisconnectedCircuitRetention"/> and its
/// dispatcher keeps running, so the server-side saves need no round trip. Only the browser-side extras (a copy kept in
/// localStorage, the notice) need the client, and each of those is bounded by <see cref="DeployDraftInterop"/> and runs
/// after the save.</para>
/// <para>Scoped like <see cref="CircuitEditActivity"/>; the circuit's teardown disposes it, which takes it out of the
/// hub.</para>
/// </remarks>
public sealed class CircuitEditFlush(
    EditFlushHub hub,
    IHostApplicationLifetime? lifetime = null,
    ILogger<CircuitEditFlush>? logger = null,
    EditActivityRegistry? registry = null) : IDisposable
{
    private readonly object gate = new();
    private readonly List<(Func<Task<EditFlushOutcome>> Run, Func<EditFlushTarget> Describe, Func<IDisposable?>? Lease)> handlers = new();
    private bool disposed;

    /// <summary>
    /// True while the app is shutting down. An editor's <c>Dispose</c> then comes from the circuit being torn down
    /// under it, not from the user leaving, so it must NOT forget the state it kept on the device.
    /// </summary>
    public bool Stopping => lifetime?.ApplicationStopping.IsCancellationRequested == true;

    /// <summary>What this circuit's open editors are, for the hub's timeout log.</summary>
    internal IReadOnlyList<EditFlushTarget> Targets
    {
        get
        {
            lock (gate)
            {
                return handlers.Select(h => h.Describe()).ToList();
            }
        }
    }

    /// <summary>Registers an editor's flush; dispose the result when the editor closes.</summary>
    /// <param name="dispatch">The component's <c>InvokeAsync</c>, so the flush runs on the circuit's sync context.</param>
    /// <param name="flush">Persists the editor's unsaved state and says how.</param>
    /// <param name="describe">Which editor, wall and user this is, read when a failure is logged.</param>
    /// <param name="lease">
    /// The editor's edit lease (read at flush time), so a run that saved its state can let that lease stop holding the
    /// deploy gate once an "updating soon" save is due (<see cref="EditActivityEntry.SavedForNotice"/>). A lease no
    /// handler names is never released early.
    /// </param>
    public IDisposable Register(
        Func<Func<Task>, Task> dispatch,
        Func<Task<EditFlushOutcome>> flush,
        Func<EditFlushTarget> describe,
        Func<IDisposable?>? lease = null)
    {
        Func<Task<EditFlushOutcome>> onCircuit = async () =>
        {
            var outcome = EditFlushOutcome.NothingToSave;
            await dispatch(async () => outcome = await flush());
            return outcome;
        };

        var entry = (onCircuit, describe, lease);
        lock (gate)
        {
            if (disposed)
            {
                return new CallbackDisposable(() => { });
            }

            handlers.Add(entry);
            if (handlers.Count == 1)
            {
                hub.Register(this);
            }
        }

        return new CallbackDisposable(() => Remove(entry));
    }

    public void Dispose()
    {
        lock (gate)
        {
            disposed = true;
            handlers.Clear();
        }

        hub.Unregister(this);
    }

    /// <summary>Runs every handler in turn; one that throws or cannot save is logged with its editor, wall and user.</summary>
    /// <param name="savedFor">
    /// The live "updating soon" notice this save is for (its NoticedAt); each editor whose state was kept is marked with
    /// it. Null for the deploy's pre-deploy flush, which clears every mark.
    /// </param>
    internal async Task<IReadOnlyList<EditFlushOutcome>> RunAsync(DateTimeOffset? savedFor = null)
    {
        List<(Func<Task<EditFlushOutcome>> Run, Func<EditFlushTarget> Describe, Func<IDisposable?>? Lease)> current;
        lock (gate)
        {
            current = new(handlers);
        }

        var outcomes = new List<EditFlushOutcome>(current.Count);
        foreach (var (run, describe, lease) in current)
        {
            // The input count before the save: an edit made while it runs must keep the lease holding.
            var held = lease?.Invoke() as CircuitEditLease;
            var inputsBefore = registry is null ? null : held?.InputsSeen(registry);
            EditFlushOutcome outcome;
            Exception? failure = null;
            try
            {
                outcome = await run();
            }
            catch (Exception ex)
            {
                outcome = EditFlushOutcome.NotSaved;
                failure = ex;
            }

            if (outcome == EditFlushOutcome.NotSaved)
            {
                var target = describe();
                logger?.LogWarning(
                    failure,
                    "Pre-deploy flush could not save the {Editor} on wall {WallId} for user {UserId}",
                    target.Editor, target.WallId, target.UserId);
            }

            if (registry is not null && held is not null)
            {
                held.MarkSavedForNotice(registry, outcome == EditFlushOutcome.NotSaved ? null : savedFor, inputsBefore);
            }

            outcomes.Add(outcome);
        }

        return outcomes;
    }

    private void Remove((Func<Task<EditFlushOutcome>> Run, Func<EditFlushTarget> Describe, Func<IDisposable?>? Lease) entry)
    {
        lock (gate)
        {
            handlers.Remove(entry);
            if (handlers.Count == 0)
            {
                hub.Unregister(this);
            }
        }
    }
}
