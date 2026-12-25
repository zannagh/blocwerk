// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Access;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Services;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// What one script of the builder (gym-map-builder.js) asks the server for. It is made for one gym and keeps to it: a call
/// still on its way when the page goes on to another gym is about the first one.
/// </summary>
public sealed class GymMapBuilderCalls(Guid gymId, IGymMapService maps, IGymPlanPictureService pictures)
{
    /// <summary>
    /// Stores the draft; called by gym-map-builder.js. A call that fails in any other way is tried again there.
    /// <paramref name="unanswered"/> is what it sent before and heard nothing of.
    /// </summary>
    [JSInvokable]
    public async Task<GymMapSaveAnswer> Save(GymMapDocument document, int revision, IReadOnlyList<GymMapDocument>? unanswered = null)
    {
        try
        {
            var saved = await maps.SaveDraftAsync(gymId, document, revision);
            if (!saved.Stored)
            {
                // It may be this very draft, stored by a call whose answer got lost.
                var stored = await maps.DraftAsync(gymId);
                var now = JsonSerializer.Serialize(stored.Document);
                if (JsonSerializer.Serialize(document) == now)
                {
                    return new(true, stored.Revision, null, null, null, await ChangesAsync());
                }

                // Or an earlier one of this page, which this one goes over.
                if (unanswered?.Any(d => JsonSerializer.Serialize(d) == now) == true)
                {
                    saved = await maps.SaveDraftAsync(gymId, document, stored.Revision);
                }
            }

            var changes = saved.Stored ? await ChangesAsync() : null;
            return new(saved.Stored, saved.Revision, saved.ChangedBy, saved.ChangedAt, null, changes);
        }
        catch (Exception ex) when (IsRefusal(ex))
        {
            return new(false, revision, null, null, ex.Message);
        }
    }

    /// <summary>The draft as it is stored now; called by gym-map-builder.js when somebody else changed it.</summary>
    [JSInvokable]
    public async Task<GymMapLoaded> Latest() => await LoadedAsync(await maps.DraftAsync(gymId));

    /// <summary>Publishes the stored draft.</summary>
    [JSInvokable]
    public async Task<GymMapSaveAnswer> Publish(int revision)
    {
        try
        {
            var published = await maps.PublishAsync(gymId, revision);
            return new(published.Stored, published.Revision, published.ChangedBy, published.ChangedAt, null);
        }
        catch (Exception ex) when (IsRefusal(ex))
        {
            return new(false, revision, null, null, ex.Message);
        }
    }

    /// <summary>What publishing the stored draft would change now.</summary>
    [JSInvokable]
    public Task<IReadOnlyList<GymMapChange>> Changes() => ChangesAsync();

    [JSInvokable]
    public Task<IReadOnlyList<GymMapVersion>> Versions() => maps.VersionsAsync(gymId);

    [JSInvokable]
    public Task<GymMapOldVersion?> Version(int number) => maps.VersionAsync(gymId, number);

    /// <summary>Stores a floor's picture; answers the sentence of a refusal, else null.</summary>
    [JSInvokable]
    public async Task<string?> PutPicture(Guid floorId, IJSStreamReference picture)
    {
        await using var held = picture;
        if (picture.Length > GymPlanPictureService.MaxBytes)
        {
            return GymPlanPictureService.TooLargeMessage;
        }

        try
        {
            await using var from = await picture.OpenReadStreamAsync(GymPlanPictureService.MaxBytes);
            using var bytes = new MemoryStream();
            await from.CopyToAsync(bytes);
            await pictures.PutAsync(gymId, floorId, bytes.ToArray());
            return null;
        }
        catch (Exception ex) when (IsRefusal(ex))
        {
            return ex.Message;
        }
    }

    [JSInvokable]
    public async Task<string?> RemovePicture(Guid floorId)
    {
        try
        {
            await pictures.RemoveAsync(gymId, floorId);
            return null;
        }
        catch (Exception ex) when (IsRefusal(ex))
        {
            return ex.Message;
        }
    }

    /// <summary>What a script is given to begin with.</summary>
    internal async Task<GymMapLoaded> LoadedAsync(GymMapDraft of) => new(
        of.Document, of.Revision, of.PublishedNumber, of.Sections, await ChangesAsync(), $"/api/gyms/{gymId}/map/pictures/");

    private static bool IsRefusal(Exception ex) =>
        ex is UserFacingException or UnauthorizedAccessException or TermsNotAcceptedException or KioskRestrictedException;

    // A draft that publishing would refuse as it is has nothing to list.
    private async Task<IReadOnlyList<GymMapChange>> ChangesAsync()
    {
        try
        {
            return await maps.ChangesAsync(gymId);
        }
        catch (UserFacingException)
        {
            return [];
        }
    }
}
