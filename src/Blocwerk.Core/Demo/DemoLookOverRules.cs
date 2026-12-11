// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Demo;

/// <summary>
/// What a look-over save may say: only about a name or photo on the list, a name only a new name that fits where it goes
/// (and, for styles and hold types, one no other of the wall's takes), a photo only one of its choices (the wall's own
/// photo has no earlier one). A refusal is an <see cref="ArgumentException"/> with words for the admin.
/// </summary>
internal static class DemoLookOverRules
{
    /// <summary>Whether <paramref name="kind"/> is a photo.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>True for the wall's and the panels' photos.</returns>
    public static bool IsPhoto(DemoLookOverKind kind) => kind is DemoLookOverKind.WallPhoto or DemoLookOverKind.PanelPhoto;

    /// <summary>The longest new name of <paramref name="kind"/>, as its column takes it (the wall's keeps its suffix).</summary>
    /// <param name="kind">A name kind.</param>
    /// <returns>The most characters.</returns>
    public static int MaxLength(DemoLookOverKind kind) => kind switch
    {
        DemoLookOverKind.WallName => 256 - DemoWallShell.NameSuffix.Length,
        DemoLookOverKind.SegmentName => 64,
        DemoLookOverKind.StyleName => WallStyle.NameMaxLength,
        DemoLookOverKind.HoldTypeName => WallHoldType.NameMaxLength,
        _ => 256,
    };

    /// <summary>Throws when <paramref name="edits"/> may not be saved against <paramref name="items"/>.</summary>
    /// <param name="items">The look-over list as it is now.</param>
    /// <param name="edits">The admin's decisions.</param>
    public static void Check(IReadOnlyList<DemoLookOverItem> items, IReadOnlyList<DemoLookOverEdit> edits)
    {
        var listed = items.Select(i => (i.Kind, i.Original)).ToHashSet();
        foreach (var edit in edits)
        {
            if (!listed.Contains((edit.Kind, edit.Original)))
            {
                throw new ArgumentException("Something on the list changed meanwhile: load the list again.");
            }

            CheckOne(edit);
        }

        var renamed = items.Select(i => edits.LastOrDefault(e => e.Kind == i.Kind && e.Original == i.Original) is { } e
                ? (i.Kind, Name: Clean(e.Replacement) ?? i.Original)
                : (i.Kind, Name: i.Replacement ?? i.Original))
            .Where(n => n.Kind is DemoLookOverKind.StyleName or DemoLookOverKind.HoldTypeName);
        if (renamed.GroupBy(n => (n.Kind, n.Name.ToUpperInvariant())).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            throw new ArgumentException($"Two of the wall's {(twice.Key.Kind == DemoLookOverKind.StyleName ? "styles" : "hold types")} would be called \"{twice.First().Name}\".");
        }
    }

    /// <summary>A new name trimmed, or null for none.</summary>
    /// <param name="replacement">What the admin typed.</param>
    /// <returns>The name, or null.</returns>
    public static string? Clean(string? replacement) =>
        string.IsNullOrWhiteSpace(replacement) ? null : replacement.Trim();

    private static void CheckOne(DemoLookOverEdit edit)
    {
        if (IsPhoto(edit.Kind))
        {
            if (Clean(edit.Replacement) is not null || !Enum.IsDefined(edit.Photo))
            {
                throw new ArgumentException("A photo is kept, replaced by the panel's earlier photo, or left out.");
            }

            if (edit.Kind == DemoLookOverKind.WallPhoto && edit.Photo == DemoPhotoChoice.EarlierPhoto)
            {
                throw new ArgumentException("The wall's own photo has no earlier one: keep it or leave it out.");
            }

            return;
        }

        if (edit.Photo != DemoPhotoChoice.Keep)
        {
            throw new ArgumentException("A name is renamed, not replaced by a photo.");
        }

        if (Clean(edit.Replacement) is { } name && name.Length > MaxLength(edit.Kind))
        {
            throw new ArgumentException($"\"{name}\" is too long: at most {MaxLength(edit.Kind)} characters.");
        }
    }
}
