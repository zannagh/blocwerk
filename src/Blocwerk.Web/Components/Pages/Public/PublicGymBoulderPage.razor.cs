// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Public;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Public;

/// <summary>A boulder of a gym for somebody who is not signed in; somebody signed in is sent to their own page.</summary>
public partial class PublicGymBoulderPage
{
    private PublicGymDetail? gym;
    private PublicGymBoulder? view;

    [Parameter]
    public Guid GymId { get; set; }

    [Parameter]
    public Guid BoulderId { get; set; }

    [CascadingParameter]
    public HttpContext? Http { get; set; }

    [Inject]
    private PublicGymReader Reader { get; set; } = null!;

    // A visitor has no scale of their own.
    private static GradeReader Reads => new(Font: true);

    private bool SignedOut => SignedOutVisitor.Is(Http);

    private string Twin => $"/gyms/{GymId}/boulders/{BoulderId}";

    private string Login => "/account/login?returnUrl=" + Uri.EscapeDataString(Twin);

    protected override async Task OnInitializedAsync()
    {
        if (Http?.User.Identity?.IsAuthenticated == true)
        {
            Http.Response.Redirect(Twin);
            return;
        }

        var ct = Http?.RequestAborted ?? default;
        view = await Reader.BoulderAsync(GymId, BoulderId, ct);
        gym = view is null ? null : await Reader.GymAsync(GymId, ct);
        PublicResponse.Apply(Http, view is not null);
    }
}
