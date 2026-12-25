// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Public;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Public;

/// <summary>A section of a gym for somebody who is not signed in; somebody signed in is sent to their own page.</summary>
public partial class PublicSectionPage
{
    private PublicGymDetail? gym;
    private PublicSection? section;

    [Parameter]
    public Guid GymId { get; set; }

    [Parameter]
    public Guid SectionId { get; set; }

    [CascadingParameter]
    public HttpContext? Http { get; set; }

    [Inject]
    private PublicGymReader Reader { get; set; } = null!;

    private string Twin => $"/gyms/{GymId}/sections/{SectionId}";

    private string Login => "/account/login?returnUrl=" + Uri.EscapeDataString(Twin);

    protected override async Task OnInitializedAsync()
    {
        if (Http?.User.Identity?.IsAuthenticated == true)
        {
            Http.Response.Redirect(Twin);
            return;
        }

        var ct = Http?.RequestAborted ?? default;
        section = await Reader.SectionAsync(GymId, SectionId, ct);
        gym = section is null ? null : await Reader.GymAsync(GymId, ct);
        PublicResponse.Apply(Http, gym is not null);
    }
}
