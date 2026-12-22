// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Nobody runs a gym without having said yes: an admin's link gives its role once, to who accepts it.</summary>
public sealed class GymInvitationTests
{
    [Fact]
    public async Task ALink_ChangesNothingUntilItIsAccepted_WorksOnce_AndIsStoredAsAHash()
    {
        using var h = new WallTestHarness();
        var (sam, kim) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "kim"));
        var (gymId, owner) = await GymKit.GymAsync(h);
        var token = (await GymKit.ServiceAs(h, owner).InviteAsync(gymId, GymRole.Moderator)).Token;

        var offer = await GymKit.ServiceAs(h, sam).InvitationAsync(token);
        Assert.Equal((gymId, "Blockhaus", GymRole.Moderator, false), (offer!.GymId, offer.GymName, offer.Role, offer.AlreadyHeld));
        Assert.Equal([(owner.Id, GymRole.Admin)], await GymKit.RolesAsync(h, gymId));
        await using var db = h.CreateContext();
        Assert.DoesNotContain(token, (await db.GymInvitations.AsNoTracking().SingleAsync()).TokenHash, StringComparison.Ordinal);

        Assert.Equal(gymId, await GymKit.ServiceAs(h, sam).AcceptInvitationAsync(token));

        // The admin sees who accepted, and when.
        var accepted = (await GymKit.ServiceAs(h, owner).MembersAsync(gymId)).Single(m => m.UserId == sam.Id);
        Assert.Equal(("sam", GymRole.Moderator), (accepted.Name, accepted.Role));
        Assert.True(accepted.Since > DateTimeOffset.UtcNow.AddMinutes(-5));
        Assert.Equal([(owner.Id, GymRole.Admin), (sam.Id, GymRole.Moderator)], await GymKit.RolesAsync(h, gymId));
        Assert.Null(await GymKit.ServiceAs(h, kim).InvitationAsync(token));
        await GoneAsync(h, kim, token);
        var entry = Assert.Single(await db.GymLog.ToListAsync());
        Assert.Equal((GymLogType.MemberSet, owner.Id, (Guid?)sam.Id), (entry.Type, entry.ActorId, entry.SubjectUserId));
    }

    [Fact]
    public async Task OnlyAdminsInvite_AndNobodyIsNamedDirectly()
    {
        using var h = new WallTestHarness();
        var (moderator, stranger) = (await GymKit.AccountAsync(h, "mod"), await GymKit.AccountAsync(h, "stranger"));
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus", (moderator, GymRole.Moderator));
        var (_, otherOwner) = await GymKit.GymAsync(h, "Other");
        var made = await GymKit.ServiceAs(h, owner).InviteAsync(gymId, GymRole.Admin);
        var id = Assert.Single(await GymKit.ServiceAs(h, owner).InvitationsAsync(gymId)).Id;

        foreach (var who in new[] { moderator, stranger, otherOwner })
        {
            var service = GymKit.ServiceAs(h, who);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.InviteAsync(gymId, GymRole.Moderator));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.InvitationsAsync(gymId));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.WithdrawInvitationAsync(gymId, id));
        }

        Assert.Equal(
            GymService.MemberNotFoundMessage,
            (await Assert.ThrowsAsync<InvalidOperationException>(() => GymKit.ServiceAs(h, owner).SetMemberAsync(gymId, stranger.Id, GymRole.Admin))).Message);
        Assert.NotNull(await GymKit.ServiceAs(h, stranger).InvitationAsync(made.Token));
        Assert.Equal(2, (await GymKit.RolesAsync(h, gymId)).Count);
    }

    [Theory]
    [InlineData("withdrawn")]
    [InlineData("expired")]
    [InlineData("gym hidden")]
    [InlineData("inviter no admin any more")]
    [InlineData("inviter suspended")]
    [InlineData("inviter erased")]
    [InlineData("invitee hidden")]
    [InlineData("invitee blocked the inviter")]
    [InlineData("inviter blocked the invitee")]
    public async Task ALinkThatNoLongerCounts_GivesNothing_WithOneAnswer(string why)
    {
        using var h = new WallTestHarness();
        var (admin, sam) = (await GymKit.AccountAsync(h, "admin"), await GymKit.AccountAsync(h, "sam"));
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (admin, GymRole.Admin));
        var token = (await GymKit.ServiceAs(h, admin).InviteAsync(gymId, GymRole.Admin)).Token;
        Assert.NotNull(await GymKit.ServiceAs(h, sam).InvitationAsync(token));

        await using (var db = h.CreateContext())
        {
            await (why switch
            {
                "withdrawn" => GymKit.ServiceAs(h, admin).WithdrawInvitationAsync(gymId, (await db.GymInvitations.SingleAsync()).Id),
                "expired" => db.GymInvitations.ExecuteUpdateAsync(s => s.SetProperty(i => i.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1))),
                "gym hidden" => GymKit.HideAsync(h, gymId),
                "inviter no admin any more" => db.GymMembers.Where(m => m.UserId == admin.Id).ExecuteUpdateAsync(s => s.SetProperty(m => m.Role, GymRole.Moderator)),
                "inviter suspended" => db.Users.Where(u => u.Id == admin.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SuspendedAt, DateTimeOffset.UtcNow)),
                "inviter erased" => db.Users.Where(u => u.Id == admin.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.DeletedAt, DateTimeOffset.UtcNow)),
                "invitee hidden" => Task.FromResult(h.DbContextFactory.HiddenAccountIds = [sam.Id]),
                "invitee blocked the inviter" => BlockAsync(h, sam, admin),
                _ => BlockAsync(h, admin, sam),
            });
        }

        Assert.Null(await GymKit.ServiceAs(h, sam).InvitationAsync(token));
        await GoneAsync(h, sam, token);
        Assert.DoesNotContain(await GymKit.RolesAsync(h, gymId), r => r.UserId == sam.Id);
    }

    [Fact]
    public async Task ASuspendedPerson_AcceptsNothing_AndTheHoldersOfARoleKeepTheirs()
    {
        using var h = new WallTestHarness();
        var (suspended, moderator) = (await GymKit.AccountAsync(h, "suspended", suspended: true), await GymKit.AccountAsync(h, "mod"));
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus", (moderator, GymRole.Moderator));
        var asModerator = (await GymKit.ServiceAs(h, owner).InviteAsync(gymId, GymRole.Moderator)).Token;
        var asAdmin = (await GymKit.ServiceAs(h, owner).InviteAsync(gymId, GymRole.Admin)).Token;

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.ServiceAs(h, suspended).AcceptInvitationAsync(asAdmin));
        foreach (var holder in new[] { owner, moderator })
        {
            var refused = await Assert.ThrowsAsync<UserFacingException>(() => GymKit.ServiceAs(h, holder).AcceptInvitationAsync(asModerator));
            Assert.Equal(GymService.AlreadyHeldMessage, refused.Message);
        }

        // Neither refusal used the links up, and a higher role is still theirs to accept.
        await GymKit.ServiceAs(h, moderator).AcceptInvitationAsync(asAdmin);
        Assert.Equal([(owner.Id, GymRole.Admin), (moderator.Id, GymRole.Admin)], await GymKit.RolesAsync(h, gymId));
        Assert.Single(await GymKit.ServiceAs(h, owner).InvitationsAsync(gymId));
    }

    [Fact]
    public async Task AHiddenGymInvitesNobody_AndAnotherGymsAdminTakesNoInvitationBack()
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h);
        var (otherId, otherOwner) = await GymKit.GymAsync(h, "Other");
        await GymKit.ServiceAs(h, owner).InviteAsync(gymId, GymRole.Moderator);
        var id = Assert.Single(await GymKit.ServiceAs(h, owner).InvitationsAsync(gymId)).Id;

        // Their own gym, but an invitation of the first one.
        await GymKit.ServiceAs(h, otherOwner).WithdrawInvitationAsync(otherId, id);
        Assert.Equal(id, Assert.Single(await GymKit.ServiceAs(h, owner).InvitationsAsync(gymId)).Id);

        await GymKit.HideAsync(h, gymId);
        var refused = await Assert.ThrowsAsync<UserFacingException>(() => GymKit.ServiceAs(h, owner).InviteAsync(gymId, GymRole.Moderator));
        Assert.Equal(GymService.HiddenGymMessage, refused.Message);
    }

    [Fact]
    public async Task WhoHasNotAcceptedTheTerms_AcceptsNoRole()
    {
        using var h = new WallTestHarness();
        var fresh = await GymKit.AccountAsync(h, "fresh");
        fresh.TermsAcceptedAt = null;
        var (gymId, owner) = await GymKit.GymAsync(h);
        var token = (await GymKit.ServiceAs(h, owner).InviteAsync(gymId, GymRole.Moderator)).Token;

        await Assert.ThrowsAsync<TermsNotAcceptedException>(() => GymKit.ServiceAs(h, fresh).AcceptInvitationAsync(token));
        Assert.Equal([(owner.Id, GymRole.Admin)], await GymKit.RolesAsync(h, gymId));
    }

    /// <summary>Two people open the same link and accept at the same moment: one gets the role. Run on Postgres.</summary>
    internal static async Task OneOfTwoAcceptsAsync(WallTestHarness h)
    {
        using var held = h;
        var (sam, kim) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "kim"));
        var (gymId, owner) = await GymKit.GymAsync(h);
        for (var round = 0; round < 5; round++)
        {
            var token = (await GymKit.ServiceAs(h, owner).InviteAsync(gymId, GymRole.Moderator)).Token;
            var tries = new[] { sam, kim }.Select(who => Task.Run(() => GymKit.ServiceAs(h, who).AcceptInvitationAsync(token))).ToList();
            await Task.WhenAll(tries).ContinueWith(_ => { }, TaskScheduler.Default);

            Assert.Single(tries, t => t.IsCompletedSuccessfully);
            Assert.Equal(GymService.InvitationGoneMessage, tries.Single(t => t.IsFaulted).Exception!.InnerException!.Message);
            Assert.Equal(2, (await GymKit.RolesAsync(h, gymId)).Count);
            await using var db = h.CreateContext();
            await db.GymMembers.Where(m => m.GymId == gymId && m.UserId != owner.Id).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task ALinkStillWorks_AfterTheInvitersAccountWasJoinedWithAnother()
    {
        using var h = new WallTestHarness();
        var (sam, target) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "target"));
        var (gymId, inviter) = await GymKit.GymAsync(h);
        var token = (await GymKit.ServiceAs(h, inviter).InviteAsync(gymId, GymRole.Moderator)).Token;

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(inviter.Id, target.Id);

        Assert.Single(await GymKit.ServiceAs(h, target).InvitationsAsync(gymId));
        Assert.Equal(gymId, await GymKit.ServiceAs(h, sam).AcceptInvitationAsync(token));
    }

    [Fact]
    public async Task AGymHasAtMostTenOpenInvitations_ExpiredOnesDoNotCount()
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h);
        var service = GymKit.ServiceAs(h, owner);
        for (var i = 0; i < GymService.OpenInvitations; i++)
        {
            await service.InviteAsync(gymId, GymRole.Moderator);
        }

        Assert.Equal(GymService.InvitationLimitMessage, (await Assert.ThrowsAsync<UserFacingException>(() => service.InviteAsync(gymId, GymRole.Moderator))).Message);
        await using var db = h.CreateContext();
        await db.GymInvitations.ExecuteUpdateAsync(s => s.SetProperty(i => i.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
        await service.InviteAsync(gymId, GymRole.Moderator);
        Assert.Single(await service.InvitationsAsync(gymId));
    }

    [Fact]
    public async Task TheSettings_AreForTheGymsPeople_AndInviteThroughALink_TheInvitationNamesNobody()
    {
        using var h = new WallTestHarness();
        var (moderator, stranger) = (await GymKit.AccountAsync(h, "mod"), await GymKit.AccountAsync(h, "stranger"));
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus", (moderator, GymRole.Moderator));
        Dictionary<string, object?> route = new() { [nameof(GymSettings.GymId)] = gymId };

        var outside = await GymPageKit.RenderAsync<GymSettings>(h, stranger, $"gyms/{gymId}/settings", route);
        Assert.Contains("Gym not found", outside.Html, StringComparison.Ordinal);
        foreach (var secret in new[] { owner.DisplayName, owner.Id.ToString(), moderator.Id.ToString() })
        {
            Assert.DoesNotContain(secret, outside.Html + outside.State(), StringComparison.OrdinalIgnoreCase);
        }

        var helper = await GymPageKit.RenderAsync<GymSettings>(h, moderator, $"gyms/{gymId}/settings", route);
        Assert.Contains(owner.DisplayName, helper.Html, StringComparison.Ordinal);
        Assert.Contains("Leave", helper.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Make a link", helper.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("role-select", helper.Html, StringComparison.Ordinal);

        var kit = await GymPageKit.RenderAsync<GymSettings>(h, owner, $"gyms/{gymId}/settings", route);
        Assert.Contains("Make a link", kit.Html, StringComparison.Ordinal);
        await kit.The<GymSettings>().InviteAsync();
        var token = kit.The<GymSettings>().Link!.Split('#')[^1];

        // The token is no part of what a browser asks the server for.
        Assert.Equal("/gyms/invitation", new Uri(kit.The<GymSettings>().Link!).PathAndQuery);
        Assert.Contains("Open the link once more", (await GymPageKit.RenderAsync<GymInvitationPage>(h, stranger, "gyms/invitation")).Html, StringComparison.Ordinal);
        var offer = await GymPageKit.RenderAsync<GymInvitationPage>(h, stranger, $"gyms/invitation#{token}");
        Assert.Contains("Help run Blockhaus?", offer.Html, StringComparison.Ordinal);
        Assert.DoesNotContain(owner.DisplayName, offer.Html + offer.State(), StringComparison.Ordinal);
        Assert.DoesNotContain(owner.Id.ToString(), offer.Html + offer.State(), StringComparison.OrdinalIgnoreCase);
        await offer.The<GymInvitationPage>().AcceptAsync();
        Assert.EndsWith($"/gyms/{gymId}", offer.Navigation.Uri, StringComparison.Ordinal);
        Assert.Contains((stranger.Id, GymRole.Moderator), await GymKit.RolesAsync(h, gymId));
    }

    private static async Task GoneAsync(WallTestHarness h, User who, string token) => Assert.Equal(
        GymService.InvitationGoneMessage,
        (await Assert.ThrowsAsync<UserFacingException>(() => GymKit.ServiceAs(h, who).AcceptInvitationAsync(token))).Message);

    private static async Task BlockAsync(WallTestHarness h, User blocker, User blocked)
    {
        await using var db = h.CreateContext();
        db.UserBlocks.Add(new UserBlock { BlockerId = blocker.Id, BlockedId = blocked.Id });
        await db.SaveChangesAsync();
    }
}
