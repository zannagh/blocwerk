// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Gyms;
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
    private IReadOnlyList<GymWallView> walls = [];
    private IReadOnlyList<GymSectionCard> sections = [];

    // The card photos' hashes as the asset reader gives them to this reader; a wall without one keeps the plain photo url.
    private IReadOnlyDictionary<Guid, string> photos = new Dictionary<Guid, string>();
    private int openReports;
    private bool preferFont = true;
    private bool loading = true;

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
    private IGymReportService Reports { get; set; } = null!;

    [Inject]
    private ICurrentUserService CurrentUser { get; set; } = null!;

    [Inject]
    private Blocwerk.Core.Access.PublicWallsSwitch PublicWalls { get; set; } = null!;

    [Inject]
    private IAssetHashReader AssetHashes { get; set; } = null!;

    protected override async Task OnParametersSetAsync()
    {
        (gym, walls, sections, openReports, loading) = (null, [], [], 0, true);
        (picked, asksSession) = (null, false);
        try
        {
            gym = await Gyms.GetAsync(GymId);
            if (gym is not null)
            {
                sections = await Boulders.SectionsAsync(GymId);
                openReports = gym.MyRole is null ? 0 : (await Reports.ListAsync(GymId, openOnly: true)).Count;
                walls = await Gyms.WallsAsync(GymId);
                photos = await AssetHashes.WallPhotosAsync(walls.Select(w => w.Id).ToList()) ?? photos;
                preferFont = (await CurrentUser.GetCurrentUserAsync()).PreferFontGrades;
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException || ex.Message == GymService.NotFoundMessage)
        {
            // A suspended account, or a gym hidden between the two reads: a missing gym, as for anybody it is hidden from.
            (gym, walls, sections) = (null, [], []);
        }

        loading = false;
    }

    private void ClimbsChanged() => climbsVersion++;

    private void SetScale(bool font) => preferFont = font;
}
