// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Administration;

/// <summary>The app admins' way to give a gym to its official owner, and to hide or show one.</summary>
public partial class GymHandOver
{
    private bool busy;

    /// <summary>Gets or sets the part of a gym's name typed.</summary>
    internal string GymName { get; set; } = string.Empty;

    /// <summary>Gets or sets the e-mail address or login name typed.</summary>
    internal string Account { get; set; } = string.Empty;

    /// <summary>Gets the gyms found; null before the first search.</summary>
    internal IReadOnlyList<GymHandOverGym>? Found { get; private set; }

    /// <summary>Gets the gym to hand over; null until one is picked.</summary>
    internal GymHandOverGym? Picked { get; private set; }

    /// <summary>Gets the accounts found; null before a search.</summary>
    internal IReadOnlyList<GymHandOverPerson>? People { get; private set; }

    /// <summary>Gets the last refusal.</summary>
    internal string? Error { get; private set; }

    /// <summary>Gets what was just done.</summary>
    internal string? Done { get; private set; }

    [Inject]
    private IGymHandOverService HandOvers { get; set; } = null!;

    [Inject]
    private ILogger<GymHandOver> Logger { get; set; } = null!;

    internal Task FindGymsAsync() => RunAsync(async () =>
    {
        (Picked, People) = (null, null);
        Found = await HandOvers.GymsAsync(GymName);
    });

    /// <summary>Picks the gym; an account found for another gym is dropped.</summary>
    internal void Pick(GymHandOverGym gym) => (Picked, People, Account, Done) = (gym, null, string.Empty, null);

    internal Task FindPeopleAsync() => RunAsync(async () => People = await HandOvers.PeopleAsync(Account));

    internal Task HandOverAsync(GymHandOverGym gym, GymHandOverPerson person) => RunAsync(async () =>
    {
        await HandOvers.HandOverAsync(gym.Id, person.Id);
        Done = $"{person.Name} runs {gym.Name} now." + (gym.IsHidden ? " It is still hidden." : string.Empty);
        (Picked, People, Account) = (null, null, string.Empty);
        Found = await HandOvers.GymsAsync(GymName);
    });

    internal Task SetHiddenAsync(GymHandOverGym gym) => RunAsync(async () =>
    {
        await HandOvers.SetHiddenAsync(gym.Id, !gym.IsHidden);
        Done = gym.IsHidden ? $"{gym.Name} is shown again." : $"{gym.Name} is hidden now.";
        Found = await HandOvers.GymsAsync(GymName);
    });

    // One thing at a time: a second tap while one is under way does nothing.
    private async Task RunAsync(Func<Task> act)
    {
        if (busy)
        {
            return;
        }

        (busy, Error, Done) = (true, null, null);
        try
        {
            await act();
        }
        catch (InvalidOperationException ex)
        {
            // "Gym not found" or "Member not found": gone or suspended since the search.
            Logger.LogInformation(ex, "A gym could not be changed");
            Error = "The gym or the account is no longer there. Search again.";
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException)
        {
            // The role was lost while the page was open: nothing found stays on screen.
            (Found, Picked, People, Error) = (null, null, null, "Only the app's admins can hand a gym over.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogError(ex, "Changing a gym failed");
            Error = "That didn't work. Please try again.";
        }
        finally
        {
            busy = false;
        }
    }
}
