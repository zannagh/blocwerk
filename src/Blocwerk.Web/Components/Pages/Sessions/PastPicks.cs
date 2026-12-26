// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Pages.Sessions;

/// <summary>The boulders ticked for a session that is being added: one result each.</summary>
public sealed class PastPicks
{
    private readonly Dictionary<Guid, (GymDayBoulder Boulder, AttemptType Type)> picks = [];

    public int Count => picks.Count;

    /// <summary>The picks by their content, not by the order they were made in.</summary>
    public string Fingerprint => string.Join(",", picks.OrderBy(p => p.Key).Select(p => $"{p.Key}:{p.Value.Type}"));

    public AttemptType? Of(Guid boulder) => picks.TryGetValue(boulder, out var pick) ? pick.Type : null;

    public void Set(GymDayBoulder boulder, AttemptType type) => picks[boulder.Id] = (boulder, type);

    public void Remove(Guid boulder) => picks.Remove(boulder);

    public void Clear() => picks.Clear();

    /// <summary>Drops what did not hang on <paramref name="day"/>, and what was sent or flashed on it already.</summary>
    public void KeepOnly(GymDay day)
    {
        var there = day.Sections.SelectMany(s => s.Boulders).Where(b => !IsDone(b)).Select(b => b.Id).ToHashSet();
        foreach (var gone in picks.Keys.Where(id => !there.Contains(id)).ToList())
        {
            picks.Remove(gone);
        }
    }

    public List<PastSessionBoulder> ForSave() => picks.Select(p => new PastSessionBoulder(p.Key, p.Value.Type)).ToList();

    /// <summary>The picks as the session's list shows them.</summary>
    public IEnumerable<SessionLoggedBoulder> Logged(bool preferFont) => picks.Values.Select(p => new SessionLoggedBoulder(
        p.Boulder.Id, p.Boulder.Name, p.Boulder.Grade is { } grade ? GradeScale.Display(grade, preferFont) : null, p.Type, 1));

    /// <summary>Whether nothing more can be said about it for that day.</summary>
    internal static bool IsDone(GymDayBoulder boulder) => boulder.Logged is AttemptType.Send or AttemptType.Flash;
}
