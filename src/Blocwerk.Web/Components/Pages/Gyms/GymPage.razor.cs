// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// One gym: its name and address, its sections, logging by grade, its walls, and the reader's climbs there. Everything is read through <see cref="IGymService"/>
/// as the signed-in reader, so a hidden gym is a missing one to anybody but its maintainers and app admins, and the
/// walls are the ones this reader may open.
/// </summary>
/// <remarks>
/// The page holds no person: not the owner, not a maintainer, no id of either. <see cref="GymView"/> names the reader's
/// own role only. Whoever adds people to this page reads them through <see cref="IGymService.MembersAsync"/>, which
/// replaces the name of somebody who does not share.
/// </remarks>
public partial class GymPage
{
    private GymView? gym;

    // Whether the claim card is offered: not on a kiosk, not to a suspended account.
    private bool canClaim;
    private IReadOnlyList<GymWallView> walls = [];
    private IReadOnlyList<GymSectionCard> sections = [];

    // The published map, when there is one with anything drawn on it: the page then opens on it.
    private GymMapDocument? map;

    // The boulders the map shows as dots and filters; null when they could not be read.
    private IReadOnlyList<GymMapBoulder>? onMap;

    // The gym as it was on the day of the past session open here for logging; null otherwise.
    private PastGymView? past;

    // The card photos' hashes as the asset reader gives them to this reader; a wall without one keeps the plain photo url.
    private IReadOnlyDictionary<Guid, string> photos = new Dictionary<Guid, string>();
    private int openReports;
    private GradeReader reads = new(Font: true);
    private bool loading = true;
    private bool favourite;

    // Counts the changes to the reader's climbs made on this page: the list below reads itself again.
    private int climbsVersion;

    /// <summary>Gets or sets the gym of the route.</summary>
    [Parameter]
    public Guid GymId { get; set; }

    [Inject]
    private IGymService Gyms { get; set; } = null!;

    [Inject]
    private ISectionBoulderService Boulders { get; set; } = null!;

    [Inject]
    private IGymMapService Maps { get; set; } = null!;

    [Inject]
    private IGymReportService Reports { get; set; } = null!;

    [Inject]
    private ICurrentUserService CurrentUser { get; set; } = null!;

    [Inject]
    private IKioskContext Kiosk { get; set; } = null!;

    [Inject]
    private Blocwerk.Core.Access.PublicWallsSwitch PublicWalls { get; set; } = null!;

    [Inject]
    private IAssetHashReader AssetHashes { get; set; } = null!;

    [Inject]
    private Blocwerk.Web.State.PastGymDay PastDay { get; set; } = null!;

    [Inject]
    private IGymPreferenceService Preferences { get; set; } = null!;

    protected override async Task OnParametersSetAsync()
    {
        (gym, walls, sections, map, onMap, openReports, loading, past) = (null, [], [], null, null, 0, true, null);
        (picked, asksSession) = (null, false);
        try
        {
            gym = await Gyms.GetAsync(GymId);
            if (gym is not null)
            {
                sections = await Boulders.SectionsAsync(GymId);
                map = sections.Count > 0 ? await ReadMapAsync() : null;
                onMap = map is null ? null : await ReadOnMapAsync();
                openReports = gym.MyRole is null ? 0 : (await Reports.ListAsync(GymId, openOnly: true)).Count;
                walls = await Gyms.WallsAsync(GymId);
                photos = await AssetHashes.WallPhotosAsync(walls.Select(w => w.Id).ToList()) ?? photos;
                var reader = await CurrentUser.GetCurrentUserAsync();
                (reads, canClaim) = (GradeReader.For(reader), reader.SuspendedAt is null && !Kiosk.IsKiosk);
                favourite = (await Preferences.FavouriteIdsAsync()).Contains(GymId);
                await ReadPastAsync();
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException || ex.Message == GymService.NotFoundMessage)
        {
            // A suspended account, or a gym hidden between the two reads: a missing gym, as for anybody it is hidden from.
            (gym, walls, sections, map) = (null, [], [], null);
        }

        loading = false;
    }

    // An extra on the page: whatever goes wrong, the sections are listed as without a map.
    private async Task<GymMapDocument?> ReadMapAsync()
    {
        try
        {
            var found = await Maps.PublishedAsync(GymId);
            return found?.Floors.Any(GymMapPart.IsDrawn) == true ? found : null;
        }
        catch (Exception ex)
        {
            Log.LogWarning(ex, "Could not read the map of gym {GymId}", GymId);
            return null;
        }
    }

    // A climb was logged from the map's sheet: the dots show what the person has done.
    private async Task ReadDotsAsync()
    {
        if (map is not null)
        {
            onMap = await ReadOnMapAsync();
            await ReadPastAsync();
        }
    }

    // As the map: without them there are no dots and no filter, and the page stands.
    private async Task<IReadOnlyList<GymMapBoulder>?> ReadOnMapAsync()
    {
        try
        {
            return await Boulders.OnMapAsync(GymId);
        }
        catch (Exception ex)
        {
            Log.LogWarning(ex, "Could not read the boulders on the map of gym {GymId}", GymId);
            return null;
        }
    }

    // While a past session here is open for logging the page shows the gym of its day: what hung then, archived since or not.
    private async Task ReadPastAsync()
    {
        past = gym is { IsHidden: false } && LoggingHere is { } open && await PastDay.ReadAsync(open) is { } day
            ? PastGymView.Of(day, sections, onMap)
            : null;
    }

    private void ClimbsChanged() => climbsVersion++;

    private void SetScale(bool font) => reads = reads with { Font = font };
}
