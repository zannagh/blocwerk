// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.EarlierPhotos;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>Code-behind of the question before an earlier photo is removed for good.</summary>
public partial class EarlierPhotoDialog
{
    private bool busy;
    private string? failure;

    /// <summary>The wall.</summary>
    [Parameter]
    public Guid WallId { get; set; }

    /// <summary>The photo.</summary>
    [Parameter]
    [EditorRequired]
    public EarlierPhoto Photo { get; set; } = default!;

    /// <summary>The photo's address at a width; null for the wall's own, which its members can open.</summary>
    [Parameter]
    public Func<EarlierPhoto, int, string?>? UrlOf { get; set; }

    /// <summary>Removes the photo; null for the way of the wall's admins.</summary>
    [Parameter]
    public Func<EarlierPhoto, Task<EarlierPhotoRemoval>>? Remove { get; set; }

    /// <summary>Raised when the question is dismissed.</summary>
    [Parameter]
    public EventCallback OnClose { get; set; }

    /// <summary>Raised once the photo is gone, with what could not be reached.</summary>
    [Parameter]
    public EventCallback<EarlierPhotoRemoval> OnRemoved { get; set; }

    [Inject]
    private IEarlierPhotoService Photos { get; set; } = default!;

    [Inject]
    private ILogger<EarlierPhotoDialog> Logger { get; set; } = default!;

    /// <summary>The photo's address at a width.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="photo">The photo.</param>
    /// <param name="width">One of the widths the server makes.</param>
    /// <returns>The address.</returns>
    internal static string? Url(Guid wallId, EarlierPhoto photo, int width) =>
        AssetUrls.Hashed(wallId, photo.Sha) is { } url ? ResponsiveImage.AtWidth(url, width) : null;

    private Task CloseAsync() => busy ? Task.CompletedTask : OnClose.InvokeAsync();

    private async Task RemoveAsync()
    {
        // A double tap lands before the disabled button reaches the phone: refuse the second run.
        if (busy)
        {
            return;
        }

        (busy, failure) = (true, null);
        EarlierPhotoRemoval? removal = null;
        try
        {
            removal = Remove is null ? await Photos.RemoveAsync(WallId, Photo.Kind, Photo.Id) : await Remove(Photo);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            failure = ActionErrorText.Sentence(ex, Logger, "The photo could not be removed. Try again.", WallId);
        }
        finally
        {
            busy = false;
        }

        if (removal is not null)
        {
            await OnRemoved.InvokeAsync(removal);
        }
    }
}
