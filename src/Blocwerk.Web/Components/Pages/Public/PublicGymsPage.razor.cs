// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Public;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Public;

/// <summary>
/// The gyms, and one gym, as somebody who is not signed in reads them: name, address, sections, map and the public walls. Nothing here
/// depends on a person: no role, no climbs, no maintainer. Somebody signed in is sent to the pages that know them.
/// </summary>
public partial class PublicGymsPage
{
    private IReadOnlyList<GymView> list = [];
    private IReadOnlyList<PublicWallListItem> walls = [];
    private GymView? gym;
    private PublicGymDetail? detail;
    private IReadOnlyList<PublicSectionBoulder> dots = [];
    private int page;
    private int? nextPage;
    private bool found = true;

    /// <summary>Gets or sets the gym of the route; none on the list.</summary>
    [Parameter]
    public Guid? GymId { get; set; }

    /// <summary>Gets or sets the request, as a static page has it.</summary>
    [CascadingParameter]
    public HttpContext? Http { get; set; }

    private string Login => "/account/login?returnUrl=" + Uri.EscapeDataString(GymId is { } id ? $"/gyms/{id}" : "/gyms");

    protected override async Task OnInitializedAsync()
    {
        if (Http?.User.Identity?.IsAuthenticated == true)
        {
            // These pages are what nobody reads; a person has their own (their role, their climbs, the grade buttons).
            Http.Response.Redirect(GymId is { } own ? $"/gyms/{own}" : "/gyms");
            return;
        }

        try
        {
            await ReadAsync(Http?.RequestAborted ?? default);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException || ex.Message == GymService.NotFoundMessage)
        {
            // Public walls are switched off, or the gym was hidden between the two reads: nothing to show.
            (found, gym, detail, list, walls, dots) = (false, null, null, [], [], []);
        }

        PublicResponse.Apply(Http, found);
    }

    private async Task ReadAsync(CancellationToken ct)
    {
        if (GymId is { } id)
        {
            detail = await Reader.GymAsync(id, ct);
            gym = detail is null ? null : await Gyms.GetAsync(id, ct);
            found = gym is not null;
            dots = detail?.Map is null ? [] : [.. (await Reader.MapBouldersAsync(id, ct)).Select(b => b.AsSectionBoulder())];
            walls = gym is null ? [] : (await Gyms.WallsAsync(id, ct)).Select(w => new PublicWallListItem(w.Id, w.Name, w.PhotoSha256)).ToList();
            return;
        }

        // By name, in pages. The search is on the signed-in list: a public page here has no form (PublicStaticPageTests).
        int.TryParse(Http?.Request.Query["page"], out var requested);
        page = Math.Clamp(requested, 0, GymService.MaxPage);
        var read = await Gyms.ListAsync(page, GymService.MaxPageSize, ct);
        (list, nextPage) = (read.Gyms, read.NextPage);
    }
}
