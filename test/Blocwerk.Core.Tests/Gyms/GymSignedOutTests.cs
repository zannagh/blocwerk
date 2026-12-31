// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Access;
using Blocwerk.Web.Components.Pages.Public;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// Somebody who is not signed in reads the gyms and one gym, and nothing else: what is not hidden, the public walls,
/// no person. Every write still needs a person, and the pages show the way in.
/// </summary>
public sealed class GymSignedOutTests
{
    [Fact]
    public async Task SignedOut_TheGymsAndAGymAreRead_WithTheWayIn_AndNothingOfAnybody()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var admin = await GymKit.AccountAsync(h, "Uwe Unshared");
        var ((gymId, owner), (hidden, _)) = (await GymKit.GymAsync(h, "Blockhaus", (admin, GymRole.Admin)), await GymKit.GymAsync(h, "Kellerwand"));
        await GymKit.HideAsync(h, hidden);
        await GymKit.PutWallIntoAsync(h, gymId);
        await GymKit.AscentsAs(h, admin).LogAsync(gymId, "7A", AttemptType.Send);

        var list = await GymPageKit.RenderAsync<PublicGymsPage>(h, null, "public/gyms");
        var gym = await GymPageKit.RenderAsync<PublicGymsPage>(h, null, $"public/gyms/{gymId}", new() { [nameof(PublicGymsPage.GymId)] = gymId });

        Assert.Contains($"href=\"/public/gyms/{gymId}\"", list.Html, StringComparison.Ordinal);
        Assert.Contains("Blockhaus", gym.Html, StringComparison.Ordinal);
        Assert.Contains("Musterstr. 1, Freiburg", gym.Html, StringComparison.Ordinal);
        Assert.Contains($"href=\"/walls/{h.WallId}\"", gym.Html, StringComparison.Ordinal);
        Assert.Contains($"href=\"/account/login?returnUrl={Uri.EscapeDataString($"/gyms/{gymId}")}\"", gym.Html, StringComparison.Ordinal);
        Assert.Contains("href=\"/account/login?returnUrl=%2Fgyms\"", list.Html, StringComparison.Ordinal);
        foreach (var page in new[] { list, gym })
        {
            var held = page.Html + page.State();
            Assert.DoesNotContain("Kellerwand", held, StringComparison.Ordinal);
            Assert.DoesNotContain("grade-button", held, StringComparison.Ordinal);
            Assert.DoesNotContain("7A", held, StringComparison.Ordinal);
            Assert.DoesNotContain("/gyms/create", held, StringComparison.Ordinal);
            foreach (var person in new[] { owner, admin, h.Owner })
            {
                Assert.DoesNotContain(person.Id.ToString(), held, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(person.Identifier, held, StringComparison.OrdinalIgnoreCase);
            }

            Assert.DoesNotContain("Uwe Unshared", held, StringComparison.Ordinal);
            Assert.DoesNotContain("Admin", held, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task SignedOut_AHiddenGym_AWallBeingUpdated_AndASwitchedOffInstallation_ShowNothing()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus");
        await GymKit.PutWallIntoAsync(h, gymId);
        Dictionary<string, object?> route = new() { [nameof(PublicGymsPage.GymId)] = gymId };

        var off = await GymPageKit.RenderAsync<PublicGymsPage>(h, null, $"public/gyms/{gymId}", route, PublicWallsSwitch.Off);
        var listOff = await GymPageKit.RenderAsync<PublicGymsPage>(h, null, "public/gyms", publicWalls: PublicWallsSwitch.Off);
        Assert.All(new[] { off, listOff }, p => Assert.DoesNotContain("Blockhaus", p.Html + p.State(), StringComparison.Ordinal));
        Assert.Contains("Public gyms aren", listOff.Html, StringComparison.Ordinal);

        await using (var db = h.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(x => x.Id == h.WallId).ExecuteUpdateAsync(s => s.SetProperty(x => x.UnderMaintenance, true));
        }

        var updating = await GymPageKit.RenderAsync<PublicGymsPage>(h, null, $"public/gyms/{gymId}", route);
        Assert.Contains("Blockhaus", updating.Html, StringComparison.Ordinal);
        Assert.DoesNotContain(h.WallId.ToString(), updating.Html + updating.State(), StringComparison.OrdinalIgnoreCase);

        await GymKit.HideAsync(h, gymId);
        var hidden = await GymPageKit.RenderAsync<PublicGymsPage>(h, null, $"public/gyms/{gymId}", route);
        Assert.Contains("Gym not found.", hidden.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Blockhaus", hidden.Html + hidden.State(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SignedOut_EveryWriteAndEveryPersonalRead_IsRefused()
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h);
        var gyms = GymKit.ServiceAs(h, null);
        var ascents = new GymAscentService(h.DbContextFactory, VisitorContentWorld.Nobody(), Microsoft.Extensions.Logging.Abstractions.NullLogger<GymAscentService>.Instance);
        var sessions = new Services.SessionService(h.DbContextFactory, VisitorContentWorld.Nobody(), Microsoft.Extensions.Logging.Abstractions.NullLogger<Services.SessionService>.Instance);

        var writes = new Func<Task>[]
        {
            () => gyms.CreateAsync(GymKit.Draft),
            () => gyms.UpdateAsync(gymId, GymKit.Draft),
            () => gyms.MembersAsync(gymId),
            () => gyms.SetMemberAsync(gymId, owner.Id, GymRole.Moderator),
            () => gyms.RemoveMemberAsync(gymId, owner.Id),
            () => gyms.HandOverAsync(gymId, owner.Id),
            () => gyms.SetHiddenAsync(gymId, true),
            () => gyms.DeleteAsync(gymId, "Blockhaus"),
            () => ascents.LogAsync(gymId, "6B", AttemptType.Send),
            () => ascents.ListMineAsync(gymId, 0, 20),
            () => ascents.DeleteMineAsync(gymId, Guid.NewGuid()),
            () => sessions.StartGymSessionAsync(gymId),
        };
        foreach (var write in writes)
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(write);
        }

        Assert.Empty(await gyms.MineAsync());

        // With the installation's public walls switched off, the reads are refused too.
        var closed = GymKit.ServiceAs(h, null, PublicWallsSwitch.Off);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => closed.GetAsync(gymId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => closed.ListAsync(0, 20));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => closed.MineAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => closed.SearchAsync("block", null));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => closed.WallsAsync(gymId));

        await using var db = h.CreateContext();
        var gym = await db.Gyms.SingleAsync();
        Assert.Equal((owner.Id, false, 0), (gym.OwnerId, gym.IsHidden, await db.GymAscents.CountAsync()));
    }

    [Theory]
    [InlineData("GET", "/gyms", "", "/public/gyms")]
    [InlineData("GET", "/gyms", "?name=block", "/public/gyms")]
    [InlineData("GET", "/gyms/3f2504e0-4f89-11d3-9a0c-0305e82c3301", "", "/public/gyms/3f2504e0-4f89-11d3-9a0c-0305e82c3301")]
    [InlineData("GET", "/gyms/3f2504e0-4f89-11d3-9a0c-0305e82c3301/sections/4f2504e0-4f89-11d3-9a0c-0305e82c3301", "", "/public/gyms/3f2504e0-4f89-11d3-9a0c-0305e82c3301/sections/4f2504e0-4f89-11d3-9a0c-0305e82c3301")]
    [InlineData("GET", "/gyms/3f2504e0-4f89-11d3-9a0c-0305e82c3301/boulders/4f2504e0-4f89-11d3-9a0c-0305e82c3301", "", "/public/gyms/3f2504e0-4f89-11d3-9a0c-0305e82c3301/boulders/4f2504e0-4f89-11d3-9a0c-0305e82c3301")]
    [InlineData("GET", "/gyms/3f2504e0-4f89-11d3-9a0c-0305e82c3301/sections/4f2504e0-4f89-11d3-9a0c-0305e82c3301/add", "", null)]
    [InlineData("GET", "/gyms/3f2504e0-4f89-11d3-9a0c-0305e82c3301/boulders/4f2504e0-4f89-11d3-9a0c-0305e82c3301/edit", "", null)]
    [InlineData("GET", "/gyms/3f2504e0-4f89-11d3-9a0c-0305e82c3301/map", "", null)]
    [InlineData("GET", "/gyms/create", "", null)]
    [InlineData("POST", "/gyms", "", null)]
    [InlineData("GET", "/gyms/3f2504e0-4f89-11d3-9a0c-0305e82c3301/settings", "", null)]
    [InlineData("GET", "/walls", "", null)]
    public void SignedOut_OnlyTheReadPages_LeadToTheirPublicCopies(string method, string path, string query, string? expected)
    {
        var context = new DefaultHttpContext();
        (context.Request.Method, context.Request.Path, context.Request.QueryString) = (method, path, new QueryString(query));

        Assert.Equal(expected, PublicGymRedirect.GymTarget(context));
        Assert.True(AnonymousReadRoutes.IsRead("GET", "/public/gyms"));
        Assert.False(AnonymousReadRoutes.IsRead("GET", "/gyms/create"));
        Assert.False(AnonymousReadRoutes.IsRead("POST", "/public/gyms"));
    }
}
