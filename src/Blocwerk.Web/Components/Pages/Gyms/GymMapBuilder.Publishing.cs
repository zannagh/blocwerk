// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <content>Publishing, earlier versions and the picture to trace; all called by the builder's script.</content>
public partial class GymMapBuilder
{
    [Inject]
    private IGymPlanPictureService Pictures { get; set; } = null!;

    /// <summary>Publishes the stored draft.</summary>
    [JSInvokable]
    public async Task<GymMapSaveAnswer> Publish(int revision)
    {
        try
        {
            var published = await Maps.PublishAsync(loadedGym, revision);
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
    public Task<IReadOnlyList<GymMapVersion>> Versions() => Maps.VersionsAsync(loadedGym);

    [JSInvokable]
    public Task<GymMapOldVersion?> Version(int number) => Maps.VersionAsync(loadedGym, number);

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
            await Pictures.PutAsync(loadedGym, floorId, bytes.ToArray());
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
            await Pictures.RemoveAsync(loadedGym, floorId);
            return null;
        }
        catch (Exception ex) when (IsRefusal(ex))
        {
            return ex.Message;
        }
    }

    private static bool IsRefusal(Exception ex) =>
        ex is UserFacingException or UnauthorizedAccessException or TermsNotAcceptedException or KioskRestrictedException;

    // A draft that publishing would refuse as it is has nothing to list.
    private async Task<IReadOnlyList<GymMapChange>> ChangesAsync()
    {
        try
        {
            return await Maps.ChangesAsync(loadedGym);
        }
        catch (UserFacingException)
        {
            return [];
        }
    }

    private async Task<GymMapLoaded> LoadedAsync(GymMapDraft of) => new(
        of.Document, of.Revision, of.PublishedNumber, of.Sections, await ChangesAsync(), $"/api/gyms/{loadedGym}/map/pictures/");
}
