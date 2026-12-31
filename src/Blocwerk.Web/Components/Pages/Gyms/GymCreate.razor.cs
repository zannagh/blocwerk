// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// Adding a gym, for whoever may still add one (others are sent on to suggest it), in two steps: the gyms with a similar name in the same town are shown first
/// (<see cref="IGymService.SearchAsync"/>), and only then is the gym added. Every refusal is the service's own words.
/// </summary>
public partial class GymCreate
{
    private bool busy;

    // The service warned that this gym is listed already, and the person has read it.
    private bool warned;

    /// <summary>Gets or sets the gym's name as typed.</summary>
    internal string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the street and number as typed.</summary>
    internal string Street { get; set; } = string.Empty;

    /// <summary>Gets or sets the town as typed: where the similar gyms are looked for, and the end of the address.</summary>
    internal string Town { get; set; } = string.Empty;

    /// <summary>Gets the gyms with a similar name in the town; null until they were asked for with what is typed now.</summary>
    internal IReadOnlyList<GymView>? Similar { get; private set; }

    /// <summary>Gets the last refusal, in the service's words.</summary>
    internal string? Error { get; private set; }

    /// <summary>Gets a value indicating whether name, street and town are all given.</summary>
    internal bool Complete => Name.Trim().Length >= 2 && Street.Trim().Length > 0 && Town.Trim().Length > 0;

    [Inject]
    private IGymService Gyms { get; set; } = null!;

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    /// <inheritdoc/>
    protected override async Task OnInitializedAsync()
    {
        if (!await Gyms.MayAddAsync())
        {
            Navigation.NavigateTo("/gyms/suggest", replace: true);
        }
    }

    // A changed name or town was not checked yet: the similar gyms are asked for again.
    private void Changed() => (Similar, Error, warned) = (null, null, false);

    /// <summary>Asks for the gyms with a similar name in the town. An answer for a name or town changed meanwhile is dropped.</summary>
    internal Task CheckAsync() => RunAsync(async () =>
    {
        var asked = (Name, Town);
        var similar = await Gyms.SearchAsync(Name, Town);
        Similar = asked == (Name, Town) ? similar : null;
    });

    /// <summary>Adds the gym and opens its page.</summary>
    internal Task CreateAsync() => RunAsync(async () =>
    {
        // Similar gyms shown above the button are the warning: pressing it goes on.
        var draft = new GymDraft(Name, GymKind.Gym, $"{Street.Trim()}, {Town.Trim()}", null, null, null) { AddAnyway = warned || Similar is { Count: > 0 } };
        try
        {
            var gym = await Gyms.CreateAsync(draft);
            Navigation.NavigateTo($"/gyms/{gym.Id}");
        }
        catch (GymTwinException)
        {
            warned = true;
            throw;
        }
    });

    // One at a time: a second tap before the button is shown as disabled does nothing.
    private async Task RunAsync(Func<Task> action)
    {
        if (busy)
        {
            return;
        }

        (busy, Error) = (true, null);
        try
        {
            await action();
        }
        catch (Exception ex) when (ex is UserFacingException or TermsNotAcceptedException or KioskRestrictedException)
        {
            Error = ex.Message;
        }
        catch (GymLimitException ex)
        {
            Error = ex.Message;
        }
        catch (UnauthorizedAccessException)
        {
            Error = "This account can't add gyms.";
        }
        finally
        {
            busy = false;
        }
    }
}
