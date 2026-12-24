// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.EarlierPhotos;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Administration;

/// <summary>Code-behind of the administrators' page for one earlier wall photo, through <see cref="IEarlierPhotoAdministration"/>.</summary>
public partial class EarlierPhotosAdmin
{
    private string term = string.Empty;
    private bool busy;
    private string? error;
    private IReadOnlyList<EarlierPhotoWall>? walls;
    private EarlierPhotoWall? shown;
    private IReadOnlyList<EarlierPhoto>? photos;
    private EarlierPhoto? asked;
    private EarlierPhotoRemoval? removed;

    [Inject]
    private IEarlierPhotoAdministration Photos { get; set; } = null!;

    [Inject]
    private ILogger<EarlierPhotosAdmin> Logger { get; set; } = null!;

    private Task FindAsync() => RunAsync(async () =>
    {
        Forget();
        walls = null;
        walls = await Photos.FindWallsAsync(term);
    });

    private Task ShowAsync(EarlierPhotoWall wall) => RunAsync(async () =>
    {
        Forget();
        photos = await Photos.LookAsync(wall.Id);
        shown = wall;
    });

    private Task<EarlierPhotoRemoval> RemoveAsync(EarlierPhoto photo) => Photos.RemoveAsAdministratorAsync(shown!.Id, photo.Kind, photo.Id);

    private Task RemovedAsync(EarlierPhotoRemoval removal) => RunAsync(async () =>
    {
        (asked, removed) = (null, removal);
        photos = await Photos.LookAsync(shown!.Id);
    });

    private string? UrlOf(EarlierPhoto photo, int width) => EarlierPhotoAdministrationEndpoint.Url(shown!.Id, photo, width);

    private void Forget() => (shown, photos, asked, removed) = (null, null, null, null);

    // One thing at a time: a second tap while one is under way does nothing.
    private async Task RunAsync(Func<Task> act)
    {
        if (busy)
        {
            return;
        }

        (busy, error) = (true, null);
        try
        {
            await act();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException)
        {
            // The role was lost while the page was open: nothing found stays on screen.
            Forget();
            (walls, error) = (null, "Only administrators can do this.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            error = ActionErrorText.Sentence(ex, Logger, "That didn't work. Please try again.", shown?.Id ?? Guid.Empty);
        }
        finally
        {
            busy = false;
        }
    }
}
