// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The wall editor's holds as they were when a save was sent, to tell what was changed while it was under way.</summary>
internal sealed class HoldsAsSent
{
    private readonly List<(Hold Hold, Hold Sent)> holds;
    private readonly Dictionary<Guid, Guid> newIds = [];

    /// <summary>Copies <paramref name="holds"/> as they are now.</summary>
    public HoldsAsSent(IEnumerable<Hold> holds) => this.holds = [.. holds.Select(h => (h, h.Clone()))];

    /// <summary>The save is over: a new hold has another id now, which its copy and all that sit on it get too.</summary>
    public void TakeNewIds()
    {
        foreach (var (hold, sent) in holds.Where(h => h.Hold.Id != h.Sent.Id))
        {
            newIds[sent.Id] = hold.Id;
            sent.Id = hold.Id;
        }

        foreach (var (hold, sent) in holds)
        {
            sent.StackedOnHoldId = NewId(sent.StackedOnHoldId);
            hold.StackedOnHoldId = NewId(hold.StackedOnHoldId);
        }
    }

    /// <summary>The id a hold has now.</summary>
    public Guid NewId(Guid id) => newIds.GetValueOrDefault(id, id);

    /// <inheritdoc cref="NewId(Guid)"/>
    public Guid? NewId(Guid? id) => id is { } old ? NewId(old) : null;

    /// <summary>The hold as it was sent, or null when it was not there.</summary>
    public Hold? Find(Guid id) => holds.Find(h => h.Sent.Id == id).Sent;

    /// <summary>The holds that are not as they were sent: copies of both, which a mark that is shown afterwards does not touch.</summary>
    public List<(Hold Now, Hold Sent)> Changed() =>
        [.. holds.Where(h => !HoldFields.Same(h.Hold, h.Sent)).Select(h => (h.Hold.Clone(), h.Sent.Clone()))];
}
