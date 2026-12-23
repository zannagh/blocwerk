// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.EarlierPhotos;
using Blocwerk.Web.State;
using Blocwerk.Web.State.Live;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>Code-behind of the "Earlier photos" section, through <see cref="IEarlierPhotoService"/>.</summary>
public partial class EarlierWallPhotos : IDisposable
{
    private static readonly IReadOnlySet<string> Kinds = new HashSet<string> { FeedKinds.WallManifest };

    private LeafFeed? feed;
    private Guid loadedWallId;
    private IReadOnlyList<EarlierPhoto>? photos;
    private EarlierPhoto? asked;
    private EarlierPhotoRemoval? removed;
    private string? failure;

    /// <summary>The wall.</summary>
    [Parameter]
    public Guid WallId { get; set; }

    /// <summary>Set behind a share link: never offered there.</summary>
    [Parameter]
    public string? ShareToken { get; set; }

    [Inject]
    private IEarlierPhotoService Photos { get; set; } = default!;

    [Inject]
    private IKioskContext KioskContext { get; set; } = default!;

    [Inject]
    private WallCacheState Cache { get; set; } = default!;

    [Inject]
    private ILogger<EarlierWallPhotos> Logger { get; set; } = default!;

    private bool Hidden => KioskContext.IsKiosk || !string.IsNullOrEmpty(ShareToken);

    /// <inheritdoc/>
    public void Dispose() => feed?.Dispose();

    protected override async Task OnParametersSetAsync()
    {
        if (WallId == loadedWallId || Hidden)
        {
            return;
        }

        loadedWallId = WallId;
        (photos, asked, removed) = (null, null, null);

        // A photo removed in the gallery, or by somebody else, goes here too; never under an open question.
        feed?.Dispose();
        feed = LeafFeed.Open(Cache, new LeafScope(WallId, null, Kinds), InvokeAsync, ReloadAsync, () => asked is not null, Logger);
        await LoadAsync();
    }

    private async Task ReloadAsync(LeafBatch batch)
    {
        await LoadAsync();
        StateHasChanged();
    }

    private async Task LoadAsync()
    {
        failure = null;
        var wallId = WallId;
        try
        {
            var read = await Photos.ListAsync(wallId);
            if (wallId == WallId)
            {
                photos = read;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            failure = ActionErrorText.Sentence(ex, Logger, "The earlier photos could not be loaded. Try again.", wallId);
        }
    }

    private Task DismissAsync()
    {
        asked = null;
        return feed?.ReleaseAsync() ?? Task.CompletedTask;
    }

    private Task RemovedAsync(EarlierPhotoRemoval removal)
    {
        (asked, removed) = (null, removal);
        return LoadAsync();
    }
}
