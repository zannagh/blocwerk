// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Shared.HoldHistory;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// What the user of the wall editor set by hand and has not saved yet. Such a value is sent even when the hold already
/// showed it: the stored hold may have another one by now.
/// </summary>
internal sealed class HandChoices
{
    // For each hold and field, the hold as it was right after the choice.
    private readonly Dictionary<(Guid Hold, string Field), Hold> chosen = [];

    /// <summary>The user has just set <paramref name="fields"/> of <paramref name="hold"/>.</summary>
    public void Note(Hold hold, params string[] fields)
    {
        var then = hold.Clone();
        foreach (var field in fields)
        {
            chosen[(hold.Id, field)] = then;
        }
    }

    /// <summary>The chosen fields whose value the hold still has: one that was taken back since does not count.</summary>
    public HashSet<string> Standing(Hold now) =>
    [
        .. chosen.Where(c => c.Key.Hold == now.Id && !HoldFields.Differences(c.Value, now).Contains(c.Key.Field))
            .Select(c => c.Key.Field),
    ];

    /// <summary>Undo or redo has moved these holds: what was chosen for a field it moved is no longer a choice.</summary>
    public void Drop(IEnumerable<HoldChange> moved)
    {
        foreach (var change in moved)
        {
            if (change is { Before: { } before, After: { } after })
            {
                foreach (var field in HoldFields.Differences(before, after))
                {
                    chosen.Remove((change.Instance.Id, field));
                }
            }
        }
    }

    /// <summary>What there is now, to forget once it is saved.</summary>
    public Dictionary<(Guid Hold, string Field), Hold> AsSent() => new(chosen);

    /// <summary>Forgets what was sent for the <paramref name="saved"/> holds, not what was chosen again since.</summary>
    public void Forget(Dictionary<(Guid Hold, string Field), Hold> sent, IReadOnlySet<Guid> saved)
    {
        foreach (var (key, then) in sent.Where(s => saved.Contains(s.Key.Hold)))
        {
            if (chosen.GetValueOrDefault(key) == then)
            {
                chosen.Remove(key);
            }
        }
    }

    public void Clear() => chosen.Clear();
}
