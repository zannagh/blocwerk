// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// Where an invitation to help run a gym is answered. Opening the link changes nothing (chat apps fetch links for their
/// preview); only the button accepts. It names the gym and the role, never who sent it.
/// </summary>
/// <remarks>
/// The token stands behind the # of the address (<see cref="Link"/>). A browser does not send that part, so it is in no
/// request log and no trace; the page reads it once its circuit is up, which knows the whole address. The link opened again
/// in the same tab changes only that part, so the browser does not load the page: it is read again then.
/// </remarks>
public partial class GymInvitationPage : IDisposable
{
    private GymInvitationOffer? offer;
    private string token = string.Empty;
    private string? error;
    private bool busy;
    private bool loading = true;

    [Inject]
    private IGymInvitationService Invitations { get; set; } = null!;

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    /// <summary>The link that carries <paramref name="token"/>.</summary>
    /// <param name="baseUri">The site's address, with its closing slash.</param>
    /// <param name="token">The invitation's token.</param>
    /// <returns>The address to send.</returns>
    internal static string Link(string baseUri, string token) => $"{baseUri}gyms/invitation#{token}";

    /// <inheritdoc />
    public void Dispose() => Navigation.LocationChanged -= OnLocationChanged;

    /// <summary>Accepts and opens the gym.</summary>
    internal async Task AcceptAsync()
    {
        if (busy)
        {
            return;
        }

        (busy, error) = (true, null);
        try
        {
            Navigation.NavigateTo($"/gyms/{await Invitations.AcceptInvitationAsync(token)}");
        }
        catch (Exception ex) when (ex is UserFacingException or TermsNotAcceptedException or KioskRestrictedException)
        {
            error = ex.Message;
        }
        catch (UnauthorizedAccessException)
        {
            error = "This account can't help run a gym.";
        }
        finally
        {
            busy = false;
        }
    }

    protected override async Task OnInitializedAsync()
    {
        if (!RendererInfo.IsInteractive)
        {
            return;
        }

        Navigation.LocationChanged += OnLocationChanged;
        await ReadAsync();
    }

    // Only this page's own address: accepting leaves for the gym.
    private void OnLocationChanged(object? sender, LocationChangedEventArgs e)
    {
        if (new Uri(e.Location).AbsolutePath == new Uri(Link(Navigation.BaseUri, string.Empty)).AbsolutePath)
        {
            _ = InvokeAsync(ReadAgainAsync);
        }
    }

    private async Task ReadAgainAsync()
    {
        try
        {
            await ReadAsync();
            StateHasChanged();
        }
        catch (Exception ex)
        {
            await DispatchExceptionAsync(ex);
        }
    }

    private async Task ReadAsync()
    {
        var opened = new Uri(Navigation.Uri).Fragment.TrimStart('#');
        GymInvitationOffer? found = null;
        try
        {
            found = await Invitations.InvitationAsync(opened);
        }
        catch (UnauthorizedAccessException)
        {
            // Shown like a link that doesn't work.
        }

        (token, offer, error, loading) = (opened, found, null, false);
    }
}
