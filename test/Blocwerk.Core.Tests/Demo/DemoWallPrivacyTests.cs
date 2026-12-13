// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Demo;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// No real person is on the demo wall: every user its rows name is the demo owner, a pseudonym or the Ghost, none of
/// them can sign in or carries anything of the source's people, and nobody is a member, holds a key or an invite.
/// </summary>
public sealed class DemoWallPrivacyTests
{
    [Fact]
    public async Task NoRowOfTheDemoWall_NamesARealUser()
    {
        using var h = new WallTestHarness();
        var s = await DemoSourceScenario.SeedAsync(h);
        var result = await DemoSourceScenario.CopyAsync(h);

        var named = await NamedUsersAsync(h, result.WallId);

        await using var db = h.CreateContext();
        var real = new[] { h.Owner.Id, s.Anna.Id, s.Ben.Id, s.Hidden.Id };
        Assert.Empty(named.Intersect(real));
        var users = await db.Users.Where(u => named.Contains(u.Id) && u.Id != GhostUser.Id).ToListAsync();
        Assert.Equal(named.Count - (named.Contains(GhostUser.Id) ? 1 : 0), users.Count);
        Assert.All(users, u => Assert.True(DemoUsers.IsDemoIdentifier(u.Identifier)));
        Assert.All(users, u => Assert.Null(u.Email ?? u.LoginUsername ?? u.PasswordHash ?? u.CustomDisplayName));
        Assert.All(users, u => Assert.Null(u.AvatarImage));
        Assert.All(users, u => Assert.DoesNotContain(u.DisplayName.Split(' ')[0], new[] { "Anna", "Ben", "Owner", "review" }));
        Assert.False(await db.UserIdentities.AnyAsync(i => named.Contains(i.UserId)));
    }

    [Fact]
    public async Task AHiddenAccountsBoulder_IsCreditedToTheGhost_AndFreeTextStaysBehind()
    {
        using var h = new WallTestHarness();
        var s = await DemoSourceScenario.SeedAsync(h);
        await using (var seed = h.CreateContext())
        {
            var boulder = await seed.Boulders.SingleAsync(b => b.Id == s.Published);
            boulder.CreatedByUserId = s.Hidden.Id;
            boulder.CustomRule = "Ask Anna for the beta";
            (await seed.Holds.SingleAsync(x => x.Id == s.LiveHold)).Name = "Ben's pinch";
            await seed.SaveChangesAsync();
        }

        var result = await DemoSourceScenario.CopyAsync(h);

        await using var db = h.CreateContext();
        var main = await db.Boulders.SingleAsync(b => b.WallId == result.WallId && b.Name == "Crimp line");
        Assert.Equal(GhostUser.Id, main.CreatedByUserId);
        Assert.Null(main.CustomRule);
        Assert.False(await db.Holds.AnyAsync(x => x.WallId == result.WallId && x.Name != null));
    }

    [Fact]
    public async Task TheDemoWall_HasNoMemberKeyInviteVisitLinkOrRunner()
    {
        using var h = new WallTestHarness();
        await DemoSourceScenario.SeedAsync(h);
        var result = await DemoSourceScenario.CopyAsync(h);

        await using var db = h.CreateContext();
        var wall = await db.Walls.SingleAsync(w => w.Id == result.WallId);
        Assert.Null(wall.JoinToken);
        Assert.Equal(DemoUsers.OwnerName, (await db.Users.SingleAsync(u => u.Id == wall.OwnerId)).DisplayName);
        Assert.False(await db.WallMembers.AnyAsync(m => m.WallId == result.WallId));
        Assert.False(await db.ApiKeys.AnyAsync(k => k.WallId == result.WallId));
        Assert.False(await db.WallVisitLinks.AnyAsync(v => v.WallId == result.WallId));
        Assert.False(await db.GpuRunnerWalls.AnyAsync(r => r.WallId == result.WallId));
    }

    [Fact]
    public void ADemoAccount_IsRecognisedByItsIdentifier()
    {
        var user = DemoUsers.Create("Mara K.");

        Assert.True(DemoUsers.IsDemoIdentifier(user.Identifier));
        Assert.False(DemoUsers.IsDemoIdentifier("mara__system:demo:1"));
        Assert.False(DemoUsers.IsDemoIdentifier(null));
    }

    [Fact]
    public void APseudonym_IsStablePerPerson_AndNeverTakesARealFirstName()
    {
        var hidden = Guid.NewGuid();
        var people = new DemoPseudonyms(["Mara Klein", "  Jonas  "], id => id == hidden);
        var anna = Guid.NewGuid();

        var first = people.For(anna);
        var many = Enumerable.Range(0, 300).Select(_ => people.For(Guid.NewGuid())).ToList();

        Assert.Equal(first, people.For(anna));
        Assert.Equal(GhostUser.Id, people.For(hidden));
        Assert.Equal(GhostUser.Id, people.For(GhostUser.Id));
        Assert.Equal(301, people.Created.Select(u => u.Id).Distinct().Count());
        Assert.Equal(301, people.Created.Select(u => u.DisplayName).Distinct().Count());
        Assert.DoesNotContain(people.Created, u => u.DisplayName.StartsWith("Mara ", StringComparison.Ordinal));
        Assert.DoesNotContain(people.Created, u => u.DisplayName.StartsWith("Jonas ", StringComparison.Ordinal));
        Assert.DoesNotContain(anna, many);
    }

    [Fact]
    public async Task NoSignIn_ResolvesOntoADemoAccount()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var user = DemoUsers.Create("Mara K.");
        await using var db = h.CreateContext();
        db.Users.Add(user);
        db.UserIdentities.Add(new Entities.UserIdentity { UserId = user.Id, Provider = "oidc", ProviderUserId = "sub-mara" });
        await db.SaveChangesAsync();

        Assert.Null(await Blocwerk.Authentication.Services.LegacyIdentityResolver.FindByProviderIdentityAsync(db, "oidc", "sub-mara"));
    }

    /// <summary>Every user a copied row of the demo wall names, column by column (see DemoWallCopyCoverageTests).</summary>
    private static async Task<List<Guid>> NamedUsersAsync(WallTestHarness h, Guid wallId)
    {
        await using var db = h.CreateContext();
        db.HiddenAccountIds = [];
        var boulders = db.Boulders.Where(b => b.WallId == wallId).Select(b => b.Id);
        var ids = new List<Guid?>();
        var wall = await db.Walls.SingleAsync(w => w.Id == wallId);
        ids.AddRange([wall.OwnerId, wall.StagedByUserId, wall.MaintenanceByUserId, wall.LookOverCompletedByUserId]);
        ids.AddRange(await db.WallPanels.Where(p => p.WallId == wallId).Select(p => p.StagedByUserId).ToListAsync());
        ids.AddRange(await db.HoldLinks.Where(l => l.WallId == wallId).Select(l => l.CreatedByUserId).ToListAsync());
        ids.AddRange(await db.Boulders.Where(b => b.WallId == wallId).Select(b => (Guid?)b.CreatedByUserId).ToListAsync());
        ids.AddRange(await db.BoulderSetters.Where(x => boulders.Contains(x.BoulderId)).Select(x => (Guid?)x.UserId).ToListAsync());
        ids.AddRange(await db.Attempts.Where(x => boulders.Contains(x.BoulderId)).Select(x => (Guid?)x.UserId).ToListAsync());
        ids.AddRange(await db.BoulderRatings.Where(x => boulders.Contains(x.BoulderId)).Select(x => (Guid?)x.UserId).ToListAsync());
        ids.AddRange(await db.WallGeometryModels.Where(m => m.WallId == wallId).Select(m => m.CreatedByUserId).ToListAsync());
        return [.. ids.OfType<Guid>().Distinct()];
    }
}
