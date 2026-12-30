// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// What the people who run a gym change: its name and address, each other's roles, invitations and the gym's own grades. Anybody else reads a
/// missing gym here. The names come from <see cref="IGymService.MembersAsync"/> alone, which hides who is hidden.
/// </summary>
public partial class GymSettings
{
    /// <summary>Asked before somebody gives up their own role.</summary>
    internal const string LeaveQuestion = "Stop helping to run this gym? You lose your role here and on the gym's walls. "
        + "Walls you added stay yours, and you can still take them out of the gym. You need a new invitation to come back.";

    private GymView? gym;
    private IReadOnlyList<GymMemberView> members = [];
    private IReadOnlyList<GymInvitationView> invitations = [];
    private Guid me;
    private GymRole inviteAs = GymRole.Moderator;
    private string? link;
    private string? copied;
    private string? error;
    private string? done;
    private bool busy;
    private int tries;
    private bool loading = true;
    private (string Name, string Address) filled = (string.Empty, string.Empty);

    /// <summary>The refusal of a save that would overwrite somebody else's change.</summary>
    internal const string ChangedMeanwhile = "Somebody else changed the name or address meanwhile. The fields show what is stored now; nothing was saved.";

    /// <summary>Gets or sets the gym of the route.</summary>
    [Parameter]
    public Guid GymId { get; set; }

    /// <summary>Gets or sets the name as typed.</summary>
    internal string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the address as typed.</summary>
    internal string Address { get; set; } = string.Empty;

    /// <summary>Gets the link of the invitation made last, shown this once.</summary>
    internal string? Link => link;

    [Inject]
    private IGymService Gyms { get; set; } = null!;

    [Inject]
    private IGymInvitationService Invitations { get; set; } = null!;

    [Inject]
    private ICurrentUserService CurrentUser { get; set; } = null!;

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    [Inject]
    private IJSRuntime JS { get; set; } = null!;

    private bool Admin => gym?.MyRole == GymRole.Admin;

    protected override async Task OnParametersSetAsync()
    {
        (link, error, done) = (null, null, null);
        await LoadAsync();
        Fill(all: true);
        loading = false;
    }

    /// <summary>Asked before an admin takes somebody's role away.</summary>
    internal static string RemoveQuestion(string name) => $"Remove {name}? They lose their role here and on the gym's walls. "
        + "Walls they added stay theirs, and they can still take them out of the gym.";

    /// <summary>
    /// Saves the name and the address; everything else of the gym stays. A field nobody typed in keeps what is stored by
    /// now, and one that somebody else changed meanwhile is not overwritten.
    /// </summary>
    internal Task SaveAsync() => RunAsync(
        async () =>
        {
            var fresh = await Gyms.GetAsync(GymId) ?? throw new InvalidOperationException(GymService.NotFoundMessage);
            var typed = (Name, Address);
            if (Overwrites(typed.Name, filled.Name, fresh.Name) || Overwrites(typed.Address, filled.Address, fresh.Address))
            {
                gym = fresh;
                Fill(all: true);
                throw new UserFacingException(ChangedMeanwhile);
            }

            var name = typed.Name != filled.Name ? typed.Name : fresh.Name;
            var address = typed.Address != filled.Address ? typed.Address : fresh.Address;
            await Gyms.UpdateAsync(GymId, new GymDraft(name, fresh.Kind, address, fresh.Latitude, fresh.Longitude, fresh.ExternalGymId));

            // What was sent counts as untouched now.
            filled = typed;
        },
        "Saved.");

    /// <summary>Changes a maintainer's role.</summary>
    internal Task SetRoleAsync(GymMemberView member, string? role) => Enum.TryParse<GymRole>(role, out var chosen)
        ? RunAsync(() => Gyms.SetMemberAsync(GymId, member.UserId, chosen), "Role changed.")
        : Task.CompletedTask;

    /// <summary>Takes a maintainer's role away, or gives up one's own.</summary>
    internal Task RemoveAsync(GymMemberView member) => RunAsync(() => Gyms.RemoveMemberAsync(GymId, member.UserId), "Removed.");

    /// <summary>Makes an invitation and shows its link.</summary>
    internal async Task InviteAsync()
    {
        await RunAsync(async () => link = GymInvitationPage.Link(Navigation.BaseUri, (await Invitations.InviteAsync(GymId, inviteAs)).Token), null);
        if (error is null)
        {
            await CopyAsync();
        }
    }

    /// <summary>Takes an open invitation back.</summary>
    internal Task WithdrawAsync(Guid invitationId) => RunAsync(
        async () =>
        {
            await Invitations.WithdrawInvitationAsync(GymId, invitationId);
            link = null;
        },
        "Invitation taken back.");

    // Typed here, and somebody else stored something different since the field was filled.
    private static bool Overwrites(string typed, string before, string stored) => typed != before && stored != before && stored != typed;

    // A field nobody typed in takes what is stored.
    private void Fill(bool all)
    {
        if (gym is null)
        {
            return;
        }

        if (all || Name == filled.Name)
        {
            Name = filled.Name = gym.Name;
        }

        if (all || Address == filled.Address)
        {
            Address = filled.Address = gym.Address;
        }
    }

    // Only who holds a role reads this page; a role lost while it is open leaves a missing gym.
    private async Task LoadAsync()
    {
        try
        {
            var read = await Gyms.GetAsync(GymId);
            var mine = read?.MyRole is not null;
            me = mine ? (await CurrentUser.GetCurrentUserAsync()).Id : Guid.Empty;
            members = mine ? await Gyms.MembersAsync(GymId) : [];
            invitations = read?.MyRole == GymRole.Admin ? await Invitations.InvitationsAsync(GymId) : [];
            gym = mine ? read : null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException || ex.Message == GymService.NotFoundMessage)
        {
            (gym, members, invitations) = (null, [], []);
        }
    }

    // The change, then everything read again: what is shown is what is stored.
    private async Task RunAsync(Func<Task> change, string? said)
    {
        if (busy)
        {
            return;
        }

        (busy, error, done) = (true, null, null);
        try
        {
            await change();
            done = said;
        }
        catch (Exception ex) when (ex is UserFacingException or KioskRestrictedException)
        {
            error = ex.Message;
        }
        catch (InvalidOperationException ex) when (ex.Message is GymService.NotFoundMessage or GymService.MemberNotFoundMessage)
        {
            error = "They don't help run this gym any more.";
        }
        catch (UnauthorizedAccessException)
        {
            error = "Only the gym's admins can change this.";
        }
        finally
        {
            await LoadAsync();
            Fill(all: false);
            tries++;
            busy = false;
        }
    }

    // Safari can refuse to copy outside a tap of its own: the field above the button is the way then.
    private async Task CopyAsync()
    {
        try
        {
            await JS.InvokeVoidAsync("navigator.clipboard.writeText", link);
            copied = "Copied to clipboard";
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or TaskCanceledException or InvalidOperationException)
        {
            copied = "Select the link above and copy it.";
        }
    }
}
