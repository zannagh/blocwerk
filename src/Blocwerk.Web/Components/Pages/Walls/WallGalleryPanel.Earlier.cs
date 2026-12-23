// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.EarlierPhotos;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>"Remove" on an earlier photo opened from the gallery, for an admin of the wall and with the settings' own question.</summary>
public partial class WallGalleryPanel
{
    private IReadOnlyList<EarlierPhoto> earlierPhotos = [];
    private EarlierPhoto? askedEarlier;
    private EarlierPhotoRemoval? earlierRemoved;
    private ElementReference removedNote;
    private bool notePending;

    [Inject]
    private IEarlierPhotoService EarlierPhotos { get; set; } = null!;

    [Inject]
    private IKioskContext KioskContext { get; set; } = null!;

    private bool OffersRemoval => IsAdmin && CurrentUserId != Guid.Empty && string.IsNullOrEmpty(ShareToken) && !KioskContext.IsKiosk;

    /// <summary>The list's entry with the very bytes on screen, when it can be removed.</summary>
    private EarlierPhoto? Removable(WallGalleryItem item) =>
        OffersRemoval && item is { Source: WallGallerySource.ResetPhoto, Sha: { } sha }
            ? earlierPhotos.FirstOrDefault(p => p.Sha == sha && p is { RemovedAt: null, IsTodays: false })
            : null;

    // Read when a photo is opened, not with the gallery: most visits open none, and an update may have come in between.
    private async Task ReadEarlierAsync()
    {
        if (!OffersRemoval)
        {
            return;
        }

        try
        {
            earlierPhotos = await EarlierPhotos.ListAsync(WallId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The photo is on screen all the same; only its "Remove" is missing.
            Logger.LogWarning(ex, "Could not read the earlier photos of wall {WallId}", WallId);
            earlierPhotos = [];
        }
    }

    private async Task EarlierRemovedAsync(EarlierPhotoRemoval removal)
    {
        (askedEarlier, earlierRemoved) = (null, removal);
        await Close();
        await ReadRangeAsync(Math.Max(items.Count, PageSize));
        notePending = true;
    }

    // The lightbox closes onto the picture it was opened from, which can be many rows below the note.
    private async Task ShowRemovedNoteAsync()
    {
        if (!notePending || earlierRemoved is null)
        {
            return;
        }

        notePending = false;
        try
        {
            await removedNote.FocusAsync();
        }
        catch (Exception)
        {
            // The page went away before the call landed; nothing to do.
        }
    }
}
