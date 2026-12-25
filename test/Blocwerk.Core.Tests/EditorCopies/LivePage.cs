// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>A rendered page at one moment.</summary>
internal sealed record LivePage(string Html, IReadOnlyList<LiveElement> Elements)
{
    /// <summary>The first element that listens to <paramref name="name"/> and fits; a tool's press is a click too.</summary>
    public LiveElement? Find(string name, Func<LiveElement, bool> fits) =>
        Elements.FirstOrDefault(e => (e.Events.ContainsKey(name) || (name == "click" && e.Events.ContainsKey("toolpress"))) && fits(e));

    /// <summary>The button a person would find by its title's or its text's beginning; "Red" is the colour before it is "Redo".</summary>
    public LiveElement? Button(string label) =>
        Button(text => text.StartsWith(label, StringComparison.Ordinal) && (text.Length == label.Length || !char.IsLetter(text[label.Length])))
        ?? Button(text => text.StartsWith(label, StringComparison.Ordinal));

    private LiveElement? Button(Func<string, bool> fits) => Find("click", e => e.Tag == "button" && (fits(e["title"]) || fits(e.Text)));
}
