// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Demo;

/// <summary>
/// What a look-over save may say: only about a name or photo on the list, a name only a new name that fits where it goes
/// (and, for styles and hold types, one no other of the wall's takes), a photo only one of its choices (the earlier photo
/// only where the list shows one). A refusal is a <see cref="UserFacingException"/> with words for the admin.
/// </summary>
public static class DemoLookOverRules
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
        foreach (var edit in edits)
        {
            var item = items.FirstOrDefault(i => i.Kind == edit.Kind && i.Original == edit.Original)
                       ?? throw new UserFacingException("Something on the list changed meanwhile: load the list again.");
            CheckOne(edit, item);
        }

        var renamed = items.Select(i => edits.LastOrDefault(e => e.Kind == i.Kind && e.Original == i.Original) is { } e
                ? (i.Kind, Name: Clean(e.Replacement) ?? i.Original)
                : (i.Kind, Name: i.Replacement ?? i.Original))
            .Where(n => n.Kind is DemoLookOverKind.StyleName or DemoLookOverKind.HoldTypeName);
        if (renamed.GroupBy(n => (n.Kind, n.Name.ToUpperInvariant())).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            throw new UserFacingException($"Two of the wall's {(twice.Key.Kind == DemoLookOverKind.StyleName ? "styles" : "hold types")} would be called \"{twice.First().Name}\".");
        }
    }

    /// <summary>A new name trimmed, or null for none.</summary>
    /// <param name="replacement">What the admin typed.</param>
    /// <returns>The name, or null.</returns>
    public static string? Clean(string? replacement) =>
        string.IsNullOrWhiteSpace(replacement) ? null : replacement.Trim();

    private static void CheckOne(DemoLookOverEdit edit, DemoLookOverItem item)
    {
        if (IsPhoto(edit.Kind))
        {
            if (Clean(edit.Replacement) is not null || !Enum.IsDefined(edit.Photo))
            {
                throw new UserFacingException("A photo is kept, replaced by the panel's earlier photo, or left out.");
            }

            // Only the earlier photo the list shows: none for the wall's own photo or a panel with no older one.
            if (edit.Photo == DemoPhotoChoice.EarlierPhoto && item.EarlierSha is null)
            {
                throw new UserFacingException("There is no earlier photo of this to use: keep it or leave it out.");
            }

            return;
        }

        if (edit.Photo != DemoPhotoChoice.Keep)
        {
            throw new UserFacingException("A name is renamed, not replaced by a photo.");
        }

        if (Clean(edit.Replacement) is { } name && name.Length > MaxLength(edit.Kind))
        {
            throw new UserFacingException($"\"{name}\" is too long: at most {MaxLength(edit.Kind)} characters.");
        }
    }
}
