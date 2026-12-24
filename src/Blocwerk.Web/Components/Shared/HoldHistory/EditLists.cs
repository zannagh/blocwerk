// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared.HoldHistory;

/// <summary>The editor's six lists of what is to be saved, beside the holds themselves.</summary>
internal sealed record EditLists(
    List<Hold> Added,
    HashSet<Guid> Updated,
    HashSet<Guid> Deleted,
    HashSet<Guid> Marked,
    HashSet<Guid> CircleReset,
    HashSet<Guid> Restacked)
{
    /// <summary>A copy that later edits do not change.</summary>
    public EditLists Copy() => new([.. Added], [.. Updated], [.. Deleted], [.. Marked], [.. CircleReset], [.. Restacked]);

    /// <summary>Whether both name the same holds.</summary>
    public bool SameAs(EditLists other) =>
        Added.SequenceEqual(other.Added) && Updated.SetEquals(other.Updated) && Deleted.SetEquals(other.Deleted)
        && Marked.SetEquals(other.Marked) && CircleReset.SetEquals(other.CircleReset) && Restacked.SetEquals(other.Restacked);

    /// <summary>Makes the lists of <paramref name="target"/>, which the editor keeps, equal to these.</summary>
    public void WriteTo(EditLists target)
    {
        target.Added.Clear();
        target.Added.AddRange(Added);
        Replace(target.Updated, Updated);
        Replace(target.Deleted, Deleted);
        Replace(target.Marked, Marked);
        Replace(target.CircleReset, CircleReset);
        Replace(target.Restacked, Restacked);
    }

    private static void Replace(HashSet<Guid> target, HashSet<Guid> with)
    {
        target.Clear();
        target.UnionWith(with);
    }
}
