// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>A rendered page at one moment.</summary>
internal sealed record LivePage(string Html, IReadOnlyList<LiveElement> Elements)
{
    /// <summary>The first element that listens to <paramref name="name"/> and fits.</summary>
    public LiveElement? Find(string name, Func<LiveElement, bool> fits) =>
        Elements.FirstOrDefault(e => e.Events.ContainsKey(name) && fits(e));

    /// <summary>The button a person would find by its title's or its text's beginning.</summary>
    public LiveElement? Button(string label) =>
        Find("click", e => e.Tag == "button" && (e["title"].StartsWith(label, StringComparison.Ordinal) || e.Text.StartsWith(label, StringComparison.Ordinal)));
}
