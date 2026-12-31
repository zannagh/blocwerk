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

    /// <summary>Gets what deleting the asked gym would touch; null while nothing is asked.</summary>
    internal GymRemovalPreview? Removal { get; private set; }

    /// <summary>Gets the gym the question to delete is about.</summary>
    internal Guid RemovalOf { get; private set; }

    /// <summary>Gets the gym to hand over; null until one is picked.</summary>
    internal GymHandOverGym? Picked { get; private set; }

    /// <summary>Gets the accounts found; null before a search.</summary>
    internal IReadOnlyList<GymHandOverPerson>? People { get; private set; }

    /// <summary>Gets what was done in the picked gym; null until one is picked.</summary>
    internal IReadOnlyList<GymLogView>? Log { get; private set; }

    /// <summary>
    /// Gets or sets the person in whose question it is chosen that everybody else loses their role. Of that person, so that the
    /// question about another one never starts with it.
    /// </summary>
    internal Guid? AloneFor { get; set; }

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

    /// <summary>Picks the gym and reads its log; an account found for another gym is dropped.</summary>
    internal Task PickAsync(GymHandOverGym gym) => RunAsync(async () =>
    {
        (Picked, People, Account, Log, AloneFor) = (null, null, string.Empty, null, null);
        Log = await HandOvers.LogAsync(gym.Id);
        Picked = gym;
    });

    internal Task FindPeopleAsync() => RunAsync(async () =>
    {
        AloneFor = null;
        People = await HandOvers.PeopleAsync(Account);
    });

    internal Task HandOverAsync(GymHandOverGym gym, GymHandOverPerson person) => RunAsync(async () =>
    {
        // Off again before it is tried: after a failure the question is asked anew.
        var alone = AloneFor == person.Id;
        AloneFor = null;
        var lost = await HandOvers.HandOverAsync(gym.Id, person.Id, alone);
        Done = $"{person.Name} runs {gym.Name} now." + (gym.IsHidden ? " It is still hidden." : string.Empty)
            + (lost == 0 ? string.Empty : $" {lost} {(lost == 1 ? "other person" : "others")} lost their role. They get a notification if they have them on.");
        (Picked, People, Account) = (null, null, string.Empty);
        Found = await HandOvers.GymsAsync(GymName);
    });

    internal Task SetHiddenAsync(GymHandOverGym gym) => RunAsync(async () =>
    {
        await HandOvers.SetHiddenAsync(gym.Id, !gym.IsHidden);
        Done = gym.IsHidden ? $"{gym.Name} is shown again." : $"{gym.Name} is hidden now.";
        Found = await HandOvers.GymsAsync(GymName);
    });

    /// <summary>The second step for a hidden gym: reads what would go, and asks.</summary>
    internal Task AskDeleteAsync(GymHandOverGym gym) => RunAsync(async () =>
    {
        (Removal, Picked) = (null, null);
        Removal = await HandOvers.PreviewDeleteAsync(gym.Id);
        RemovalOf = gym.Id;
    });

    internal Task DeleteAsync(GymHandOverGym gym, string typedName, bool removeNames) => RunAsync(async () =>
    {
        await HandOvers.DeleteAsync(gym.Id, typedName, removeNames);
        (Removal, Done) = (null, $"{gym.Name} is deleted.");
        Found = await HandOvers.GymsAsync(GymName);
    });

    /// <summary>Who runs the gym, and how many others have a role in it.</summary>
    internal static string RunBy(GymHandOverGym gym)
    {
        var by = gym.Maintainer is null ? "Nobody runs it: the account was deleted." : $"Run by {gym.Maintainer}";
        return gym.Helpers == 0 ? by : $"{by.TrimEnd('.')}, with {gym.Helpers} {(gym.Helpers == 1 ? "other" : "others")} who {(gym.Helpers == 1 ? "has" : "have")} a role";
    }

    /// <summary>What is asked before the gym is handed over; it says what the choice does.</summary>
    internal string Question(GymHandOverGym gym, GymHandOverPerson person) =>
        $"Hand {gym.Name} over to {person.Name}? They run it from then on. " + (AloneFor == person.Id
            ? "Everybody else who runs it or helps loses their role, and open invitations stop working. They get a notification if they have them on. To undo it, each of them has to be invited again."
            : "Whoever runs it now stays one of its admins.")
        + " Each wall stays with its owner.";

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
        catch (UserFacingException ex)
        {
            Error = ex.Message;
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
            (Found, Picked, People, Log, Error) = (null, null, null, null, "Only the app's admins can hand a gym over.");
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
