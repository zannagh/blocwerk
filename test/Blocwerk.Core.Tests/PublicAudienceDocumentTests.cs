// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The public audience on a public wall: the wall, its holds and its published boulders, with no person in them. Nothing
/// makes a wall public in the product yet, so each test flags one by hand.
/// </summary>
public sealed class PublicAudienceDocumentTests
{
    [Fact]
    public async Task AnAnonymousReader_OfAPublicWall_IsThePublicAudience_AndGetsThreeDocuments()
    {
        using var f = await PublicFixtureAsync();
        f.Caller = null;

        var access = await f.AccessAsync();
        var index = await f.IndexAsync();

        Assert.Equal(DocumentAudience.Public, access.Audience);
        Assert.Equal(
            new[] { DataDocumentKinds.Boulders, DataDocumentKinds.Holds, DataDocumentKinds.Wall },
            index.Docs.Select(d => d.Kind).Order().ToArray());
    }

    [Fact]
    public async Task ASignedInStranger_OfAPublicWall_IsThePublicAudience_NotAGuestOrAMember()
    {
        using var f = await PublicFixtureAsync();
        f.Caller = new Blocwerk.Core.Entities.User { Identifier = "stranger@test", DisplayName = "Stranger" };

        Assert.Equal(DocumentAudience.Public, (await f.AccessAsync()).Audience);
    }

    [Fact]
    public async Task APrivateWall_IsNeverReadAsPublic_AndAMissingOneAnswersTheSame()
    {
        using var f = await PublicFixtureAsync();
        f.Caller = null;

        var otherWall = await f.AccessAsync(wallId: f.OtherWallId);
        var missing = await f.AccessAsync(wallId: Guid.NewGuid());
        var badToken = await f.AccessAsync("nope", f.OtherWallId);

        Assert.Null(otherWall.Audience);
        Assert.Null(missing.Audience);
        Assert.Equal(otherWall.Refusal, missing.Refusal);
        Assert.Null(badToken.Audience);
    }

    [Fact]
    public async Task AKioskTablet_OfAnotherWall_DoesNotReadAPublicWall()
    {
        using var f = await PublicFixtureAsync();
        f.Caller = null;
        f.BindKiosk(f.OtherWallId);

        Assert.Null((await f.AccessAsync()).Audience);
    }

    [Fact]
    public async Task ABoulderDocument_HasPublishedUnarchivedBouldersOnly_AndNamesNoSetter()
    {
        using var f = await PublicFixtureAsync();
        f.Caller = null;

        var document = await f.DocumentAsync<BouldersDocument>(DataDocumentKinds.Boulders);

        Assert.Equal(f.EveryonesBoulders, document.Boulders.Select(b => b.Id).Order().ToList());
        Assert.DoesNotContain(document.Boulders, b => b.Id == f.DraftId || b.Id == f.ArchivedId);
        Assert.All(document.Boulders, b => Assert.Equal(DocumentAudiences.PublicByline, b.SetBy));
        Assert.All(document.Boulders, b => Assert.Equal(BoulderStatsCounts(), b.Stats));
    }

    [Fact]
    public async Task NoPublicDocument_ContainsAUserId_ANameOrAnEmail()
    {
        using var f = await PublicFixtureAsync();
        f.Caller = null;
        var access = await f.AccessAsync();
        var index = await f.IndexAsync();
        var people = new[] { f.Setter, f.Member, f.Harness.Owner };

        foreach (var entry in index.Docs)
        {
            var stored = (await f.Service().GetAsync(f.WallId, access.Audience!.Value, entry.Kind, entry.Sha, default))!;
            var text = Encoding.UTF8.GetString(stored.Json);
            foreach (var person in people)
            {
                Assert.DoesNotContain(person.Id.ToString(), text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(person.DisplayName, text, StringComparison.Ordinal);
                Assert.DoesNotContain(person.Identifier, text, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public async Task ASetterWhoSharesTheirInfo_IsNamed_TheOthersStayASetter_AndWithdrawingTakesTheNameBack()
    {
        using var f = await PublicFixtureAsync();
        f.Caller = null;
        var before = (await f.DocumentAsync<BouldersDocument>(DataDocumentKinds.Boulders)).Boulders.Single(b => b.Id == f.PublishedId);
        var oldSha = DataDocumentFixture.Sha(await f.IndexAsync(), DataDocumentKinds.Boulders);

        await SetSharingAsync(f, f.Setter.Id, true);
        var named = await f.DocumentAsync<BouldersDocument>(DataDocumentKinds.Boulders);
        var namedSha = DataDocumentFixture.Sha(await f.IndexAsync(), DataDocumentKinds.Boulders);
        await SetSharingAsync(f, f.Setter.Id, false);
        var withdrawn = await f.DocumentAsync<BouldersDocument>(DataDocumentKinds.Boulders);

        Assert.Equal(DocumentAudiences.PublicByline, before.SetBy);
        Assert.Equal(f.Setter.DisplayName, named.Boulders.Single(b => b.Id == f.PublishedId).SetBy);
        Assert.NotEqual(oldSha, namedSha);
        Assert.Equal(DocumentAudiences.PublicByline, withdrawn.Boulders.Single(b => b.Id == f.PublishedId).SetBy);
        Assert.DoesNotContain(f.Setter.Id.ToString(), System.Text.Json.JsonSerializer.Serialize(named), StringComparison.OrdinalIgnoreCase);

        // The document that named them is not served again, even to a visitor who kept its sha.
        Assert.Null(await f.Service().GetAsync(f.WallId, DocumentAudience.Public, DataDocumentKinds.Boulders, namedSha, default));
    }

    [Fact]
    public async Task ASharingSetter_OnTheHiddenList_OrErased_IsStillASetter()
    {
        using var f = await PublicFixtureAsync();
        f.Caller = null;
        await SetSharingAsync(f, f.Setter.Id, true);
        ((TestRootDbContextFactory)f.Harness.RootContextFactory).HiddenAccountIds = [f.Setter.Id];
        var hidden = await f.DocumentAsync<BouldersDocument>(DataDocumentKinds.Boulders);

        ((TestRootDbContextFactory)f.Harness.RootContextFactory).HiddenAccountIds = [];
        await using (var db = f.Harness.CreateContext())
        {
            await db.Users.Where(u => u.Id == f.Setter.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.DeletedAt, DateTimeOffset.UtcNow));
        }

        var erased = await f.DocumentAsync<BouldersDocument>(DataDocumentKinds.Boulders);

        Assert.All(hidden.Boulders, b => Assert.Equal(DocumentAudiences.PublicByline, b.SetBy));
        Assert.All(erased.Boulders, b => Assert.Equal(DocumentAudiences.PublicByline, b.SetBy));
    }

    [Fact]
    public async Task ASharingSetter_WhoLeftTheWall_IsASetterAgain()
    {
        using var f = await PublicFixtureAsync();
        f.Caller = null;
        await SetSharingAsync(f, f.Setter.Id, true);
        var named = await f.DocumentAsync<BouldersDocument>(DataDocumentKinds.Boulders);
        await using (var db = f.Harness.CreateContext())
        {
            await db.WallMembers.Where(m => m.WallId == f.WallId && m.UserId == f.Setter.Id).ExecuteDeleteAsync();
        }

        var left = await f.DocumentAsync<BouldersDocument>(DataDocumentKinds.Boulders);

        Assert.Equal(f.Setter.DisplayName, named.Boulders.Single(b => b.Id == f.PublishedId).SetBy);
        Assert.Equal(DocumentAudiences.PublicByline, left.Boulders.Single(b => b.Id == f.PublishedId).SetBy);
    }

    private static async Task SetSharingAsync(DataDocumentFixture f, Guid userId, bool shares)
    {
        await using var db = f.Harness.CreateContext();
        await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.SharesInfoOnPublicWalls, shares));
    }

    [Fact]
    public async Task AWallInUpdateMode_IsClosedToThePublic_AndAShareLinkIsNoWayRound()
    {
        using var f = await PublicFixtureAsync();
        await using (var db = f.Harness.CreateContext())
        {
            var wall = await db.Walls.FindAsync(f.WallId);
            wall!.UnderMaintenance = true;
            wall.MaintenanceByUserId = f.Setter.Id;
            await db.SaveChangesAsync();
        }

        f.Caller = null;

        // While it is updated the wall reads as a private wall to a visitor, so no public document says who updates it.
        Assert.Null((await f.AccessAsync()).Audience);
        Assert.Null(await f.Service().IndexAsync(f.WallId, DocumentAudience.Public, default));
        Assert.Equal(DocumentAudience.Public, (await f.AccessAsync(DataDocumentFixture.ShareToken)).Audience);
    }

    [Theory]
    [InlineData(DataDocumentKinds.Gallery)]
    [InlineData(DataDocumentKinds.Comments)]
    public async Task ThePeopleDocuments_AreNotServedToThePublic_WhateverShaIsAsked(string kind)
    {
        using var f = await PublicFixtureAsync();
        f.Caller = null;
        var sha = (await f.Service().IndexAsync(f.WallId, DocumentAudience.Outsider, default))!.Docs.Single(d => d.Kind == kind).Sha;

        var served = await f.Service().GetAsync(f.WallId, DocumentAudience.Public, kind, sha, default);

        Assert.Null(served);
    }

    [Fact]
    public async Task AStoredPublicDocument_IsNotServed_OnceTheWallIsPrivateAgain()
    {
        using var f = await PublicFixtureAsync();
        f.Caller = null;
        var index = await f.IndexAsync();
        var sha = DataDocumentFixture.Sha(index, DataDocumentKinds.Wall);
        Assert.NotNull(await f.Service().GetAsync(f.WallId, DocumentAudience.Public, DataDocumentKinds.Wall, sha, default));

        await SetPublicAsync(f, f.WallId, false);

        Assert.Null(await f.Service().GetAsync(f.WallId, DocumentAudience.Public, DataDocumentKinds.Wall, sha, default));
        Assert.Null(await f.Service().IndexAsync(f.WallId, DocumentAudience.Public, default));
    }

    [Fact]
    public async Task APublicDocument_IsNeverBuilt_ForAWallThatIsNotPublic()
    {
        using var f = await PublicFixtureAsync();

        Assert.Null(await f.Service().IndexAsync(f.OtherWallId, DocumentAudience.Public, default));
    }

    [Fact]
    public void ThePublicClass_SeesNoDraftsArchiveStatsOrMine_AndIsHandedTheWallsOwnMark()
    {
        Assert.False(DocumentAudiences.SeesDrafts(DocumentAudience.Public));
        Assert.False(DocumentAudiences.SeesArchived(DocumentAudience.Public));
        Assert.False(DocumentAudiences.SeesStats(DocumentAudience.Public, demoWall: true));
        Assert.False(DocumentAudiences.SeesMine(DocumentAudience.Public));
        Assert.True(DocumentAudiences.IsOutside(DocumentAudience.Public));
    }

    [Fact]
    public async Task AShareToken_OpensNoMoreThanAPublicWallItself_AndAPrivateWallAsBefore()
    {
        using var f = await PublicFixtureAsync();
        f.Caller = null;

        Assert.Equal(DocumentAudience.Public, (await f.AccessAsync(DataDocumentFixture.ShareToken)).Audience);
        f.Caller = new User { Identifier = "stranger@test", DisplayName = "Stranger" };
        Assert.Equal(DocumentAudience.Public, (await f.AccessAsync(DataDocumentFixture.ShareToken)).Audience);

        await SetPublicAsync(f, f.WallId, false);
        Assert.Equal(DocumentAudience.Outsider, (await f.AccessAsync(DataDocumentFixture.ShareToken)).Audience);
    }

    /// <summary>The day is public, the time would tell when somebody was at the wall. The order within a day stays.</summary>
    [Fact]
    public async Task AReportedBoulder_IsLeftOutUntilTheReportIsDecided_AndBouldersCarryTheirDayOnly()
    {
        using var f = await PublicFixtureAsync();
        f.Caller = null;
        var day = new DateTimeOffset(2026, 11, 3, 0, 0, 0, TimeSpan.Zero);
        await using (var db = f.Harness.CreateContext())
        {
            await db.Boulders.Where(b => b.Id == f.PublishedId).ExecuteUpdateAsync(s => s.SetProperty(b => b.CreatedAt, day.AddHours(19)).SetProperty(b => b.PublishedAt, day.AddHours(20)));
            await db.Boulders.Where(b => b.Id == f.HistoricId).ExecuteUpdateAsync(s => s.SetProperty(b => b.CreatedAt, day.AddHours(18)));
        }

        var before = (await f.DocumentAsync<BouldersDocument>(DataDocumentKinds.Boulders)).Boulders;
        await using (var db = f.Harness.CreateContext())
        {
            db.Add(new ContentReport { WallId = f.WallId, ReporterId = f.Member.Id, TargetKind = ReportTargetKind.Boulder, TargetId = f.PublishedId, TargetUserId = f.Setter.Id });
            await db.SaveChangesAsync();
        }

        var open = (await f.DocumentAsync<BouldersDocument>(DataDocumentKinds.Boulders)).Boulders;
        await using (var db = f.Harness.CreateContext())
        {
            await db.ContentReports.ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, ReportStatus.Dismissed));
        }

        var decided = (await f.DocumentAsync<BouldersDocument>(DataDocumentKinds.Boulders)).Boulders;

        Assert.Equal((day.AddHours(12).AddSeconds(1), day.AddHours(12)), (before.Single(b => b.Id == f.PublishedId).CreatedAt, before.Single(b => b.Id == f.PublishedId).PublishedAt));
        Assert.Equal(day.AddHours(12), before.Single(b => b.Id == f.HistoricId).CreatedAt);
        Assert.Equal([f.HistoricId], open.Select(b => b.Id));
        Assert.Equal(before.Select(b => b.Id), decided.Select(b => b.Id));
    }

    [Fact]
    public async Task ThroughThePolicyAndTheGate_AStrangerAndAJunkTokenReadThePublicClass_AndNoTokenIsStoppedFirst()
    {
        using var f = await PublicFixtureAsync();
        var policy = DeviceKeyPolicies.BuildPublicRead(new AuthorizationPolicyBuilder());
        var nobody = new ClaimsPrincipal(new ClaimsIdentity());

        // The routes carry that policy: what is evaluated here is what guards them.
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthorization();
        await using var app = builder.Build();
        app.MapWallDocuments();
        var guarded = ((IEndpointRouteBuilder)app).DataSources.SelectMany(d => d.Endpoints).OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText is DocumentEndpoints.IndexRoute or DocumentEndpoints.Route)
            .ToList();
        Assert.Equal(2, guarded.Select(e => e.RoutePattern.RawText).Distinct().Count());
        Assert.All(guarded, e => Assert.Contains(e.Metadata.GetOrderedMetadata<IAuthorizeData>(), a => a.Policy == BlocwerkPolicies.PublicRead));

        // A signed-in stranger: the policy admits any signed-in person, the gate then gives the public class only.
        f.Caller = new User { Identifier = "stranger@test", DisplayName = "Stranger" };
        Assert.True(await DeviceKeySyncPolicyTests.AllowsAsync(policy, FeedRouteFixture.SignedIn()));
        var stranger = await f.IndexHttpAsync();
        Assert.Equal(StatusCodes.Status200OK, stranger.Response.StatusCode);
        Assert.Equal(DocumentAudience.Public, (await f.AccessAsync()).Audience);

        // Nobody, with a token that opens nothing: the policy lets the request in, the gate gives the public class.
        f.Caller = null;
        Assert.True(await DeviceKeySyncPolicyTests.AllowsAsync(policy, nobody, shareToken: "junk"));
        var junk = await f.IndexHttpAsync("junk");
        Assert.Equal(StatusCodes.Status200OK, junk.Response.StatusCode);
        Assert.Equal(DocumentAudience.Public, (await f.AccessAsync("junk")).Audience);
        var kinds = JsonSerializer.Deserialize<DataDocumentIndex>(
            ((MemoryStream)junk.Response.Body).ToArray(), DataDocumentSchema.Options)!.Docs.Select(d => d.Kind).Order().ToArray();
        Assert.Equal(new[] { DataDocumentKinds.Boulders, DataDocumentKinds.Holds, DataDocumentKinds.Wall }, kinds);

        // The same junk token on a private wall opens nothing, and nobody without a token is stopped by the policy
        // before any gate runs while the instance switch is off (the policy evaluated here has no switch, which is off).
        // With it on, PublicReadPolicyTests and PublicReadPipelineTests cover the caller with nothing.
        Assert.Equal(StatusCodes.Status404NotFound, (await f.IndexHttpAsync("junk", f.OtherWallId)).Response.StatusCode);
        Assert.False(await DeviceKeySyncPolicyTests.AllowsAsync(policy, nobody));
    }

    private static BouldersDocumentStats BoulderStatsCounts() => new(0, 0, null);

    private static async Task<DataDocumentFixture> PublicFixtureAsync()
    {
        var f = new DataDocumentFixture();
        await f.SeedAsync();
        await SetPublicAsync(f, f.WallId, true);
        f.Kiosk.IsKiosk.Returns(false);
        return f;
    }

    private static async Task SetPublicAsync(DataDocumentFixture f, Guid wallId, bool isPublic)
    {
        await using var db = f.Harness.CreateContext();
        (await db.Walls.FirstAsync(w => w.Id == wallId)).IsPublic = isPublic;
        await db.SaveChangesAsync();
    }
}
