// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Web.Endpoints;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Public;

/// <summary>Ways a made-up name could be tied to a real one from outside the page it stands on: a boulder's title, a second link, an earlier visit.</summary>
public sealed class GuestLinkedNamesTests
{
    private const string Setter = "a setter";
    private const string Token = "wall-share-token";
    private static readonly DateTimeOffset Yesterday = DateTimeOffset.UtcNow.AddDays(-1);

    [Theory]
    [InlineData("Theodoras Dach", null, true)]
    [InlineData("Roof", "no heels, says Theodora", true)]
    [InlineData("Roof", "no heels", false)]
    public async Task ABoulderThatNamesItsSetter_HasNoMadeUpNameBesideIt(string title, string? rule, bool telling)
    {
        using var w = await WorldAsync();
        await using (var db = w.Harness.CreateContext())
        {
            await db.Boulders.Where(b => b.Id == w.BoulderId).ExecuteUpdateAsync(s => s.SetProperty(b => b.Name, title).SetProperty(b => b.CustomRule, rule));
            db.Add(new ActivityLogEntry { WallId = w.Harness.WallId, UserId = w.Hidden.Id, Type = ActivityType.BoulderCreated, BoulderId = w.BoulderId, Timestamp = Yesterday });
            await db.SaveChangesAsync();
        }

        var page = (await GuestKit.Reader(w).ReadAsync(w.Harness.WallId))!;

        Assert.Equal(title, page.Wall.Boulders.Single().Name);
        Assert.Equal(telling, page.Credits[w.BoulderId] == Setter);
        Assert.Equal(telling ? 0 : 1, page.People.Activity.Count);
    }

    [Fact]
    public async Task WhoeverSharedBefore_IsInNoneOfTheThreeViews_AndSetsAsASetter()
    {
        using var w = await WorldAsync();
        await w.CommentAsync(w.Hidden, "my words");
        await w.SetSharingAsync(w.Hidden.Id, true);
        var shared = (await GuestKit.Reader(w).ReadAsync(w.Harness.WallId))!.Credits[w.BoulderId];
        await w.SetSharingAsync(w.Hidden.Id, false);

        var page = await GuestKit.Reader(w).ReadAsync(w.Harness.WallId);
        var guest = await GuestKit.BoulderAsync(w);
        var route = (await w.GetAsync(VisitorContentEndpoints.CommentsAsync, w.NewVisit(), w.BoulderId))!;

        Assert.Equal("Theodora Lindqvist", shared);
        Assert.Equal(Setter, page!.Credits[w.BoulderId]);
        Assert.Empty(guest.Comments);
        Assert.Empty(guest.Activity);
        Assert.Equal(0, JsonDocument.Parse(route).RootElement.GetArrayLength());
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task TwoAccountsBecomeOne_AndSharingBeforeIsKept(bool source, bool target)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        var (from, to) = (await h.AddMemberAsync("from@test", WallRole.Member), await h.AddMemberAsync("to@test", WallRole.Member));
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == from.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SharedInfoBefore, source));
            await db.Users.Where(u => u.Id == to.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SharedInfoBefore, target));
        }

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(from.Id, to.Id);

        await using var after = h.CreateContext();
        Assert.Equal(source || target, (await after.Users.SingleAsync(u => u.Id == to.Id)).SharedInfoBefore);
    }

    /// <summary>Beside the public page, a link that names the setters would tell who its made-up names are.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task AVisitorLinkAndAShareLink_NameOnlySharersOnAPublicWall_AndEverySetterOnAPrivateOne(bool isPublic, bool shareLink)
    {
        using var w = await WorldAsync(coSetter: true);
        await w.SetPublicAsync(isPublic);
        var (walls, boulders, log) = Services(w, shareLink ? null : VisitFixture.Visitor(w.Harness.WallId));

        var wall = shareLink ? await walls.GetWallByShareTokenAsync(Token) : await walls.GetWallAsync(w.Harness.WallId);
        var names = await walls.GetBoulderSetterNamesAsync(w.Harness.WallId, shareLink ? Token : null);
        var boulder = shareLink ? await boulders.GetBoulderByShareTokenAsync(w.BoulderId, Token) : await boulders.GetBoulderAsync(w.BoulderId);
        var said = string.Join('|', [
            BoulderSetterNames.Describe(null, wall!.Boulders.Single().CreatedBy), BoulderSetterNames.Format(names[w.BoulderId]),
            BoulderSetterNames.Describe(null, boulder!.CreatedBy), BoulderSetterNames.Format(boulder.Setters.Select(s => s.User.Name))]);

        Assert.Equal(!isPublic, said.Contains("Theodora", StringComparison.Ordinal));
        Assert.Equal(isPublic, said.Contains(Setter, StringComparison.Ordinal));
        Assert.Contains(w.Sharing.Name, said, StringComparison.Ordinal);
        if (shareLink && isPublic)
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => log.GetBoulderActivityAsync(w.BoulderId, shareToken: Token));
        }
        else
        {
            var entry = Assert.Single((await log.GetBoulderActivityAsync(w.BoulderId, shareToken: shareLink ? Token : null)).Items);
            Assert.Equal(isPublic ? Setter : "Theodora Lindqvist", entry.User.Name);
        }

        await using var db = w.Harness.CreateContext();
        Assert.Equal(w.Hidden.Id, (await db.Boulders.SingleAsync()).CreatedByUserId);
    }

    [Fact]
    public async Task AShareLink_OpensNoCommentOfAPublicWall_AndAMemberStillReadsThem()
    {
        using var w = await WorldAsync();
        await w.CommentAsync(w.Hidden, "words");
        var h = w.Harness;
        var comments = new CommentService(h.DbContextFactory, h.CurrentUser, h.ActivityLog, NullLogger<CommentService>.Instance);

        h.ActingUser = w.Sharing;
        Assert.Single((await comments.GetCommentsAsync(w.BoulderId, shareToken: Token)).Items);
        VisitFixture.GoAnonymous(h);
        Assert.Empty((await comments.GetCommentsAsync(w.BoulderId, shareToken: Token)).Items);
        await w.SetPublicAsync(false);
        Assert.Single((await comments.GetCommentsAsync(w.BoulderId, shareToken: Token)).Items);
    }

    /// <summary>The page behind a share link shows the proposal too, and it opens while the wall is being updated.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhoProposedAGrade_IsForMembersOnly_OnAPublicWall(bool isPublic)
    {
        using var w = await WorldAsync();
        await w.SetPublicAsync(isPublic);
        var h = w.Harness;
        await using (var db = h.CreateContext())
        {
            db.Add(new GradeProposal { BoulderId = w.BoulderId, ProposedByUserId = w.Hidden.Id, ProposedGrade = "7A" });
            await db.SaveChangesAsync();
        }

        var boulders = new BoulderService(h.DbContextFactory, h.CurrentUser, h.ActivityLog, NullLogger<BoulderService>.Instance);
        var stranger = await w.VisitorBlockingAsync(w.Sharing);

        h.ActingUser = w.Sharing;
        Assert.Equal("Theodora Lindqvist", (await boulders.GetActiveProposalAsync(w.BoulderId))!.ProposedBy.Name);
        h.ActingUser = stranger;
        await AssertOutsiderAsync();
        VisitFixture.GoAnonymous(h);
        await AssertOutsiderAsync();

        async Task AssertOutsiderAsync()
        {
            var read = (await boulders.GetActiveProposalAsync(w.BoulderId))!;
            Assert.Equal("7A", read.ProposedGrade);
            Assert.Equal(isPublic, read.ProposedBy.Name != "Theodora Lindqvist");
            Assert.Equal(isPublic, read.ProposedByUserId != w.Hidden.Id);
        }
    }

    /// <summary>A member who opens the link is still known as the boulder's setter there.</summary>
    [Fact]
    public async Task AMemberOnAShareLink_ReadsTheSetters_AsOnTheWallsOwnPage()
    {
        using var w = await WorldAsync(coSetter: true);
        var h = w.Harness;
        h.ActingUser = w.Hidden;
        var walls = new WallService(h.DbContextFactory, h.CurrentUser, h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance);
        var boulders = new BoulderService(h.DbContextFactory, h.CurrentUser, h.ActivityLog, NullLogger<BoulderService>.Instance);

        var boulder = await boulders.GetBoulderByShareTokenAsync(w.BoulderId, Token);

        Assert.Equal(w.Hidden.Id, boulder!.CreatedByUserId);
        Assert.Contains(boulder.Setters, s => s.UserId == w.Hidden.Id);
        Assert.Equal(w.Hidden.Id, (await walls.GetWallByShareTokenAsync(Token))!.Boulders.Single().CreatedByUserId);
        Assert.Contains("Theodora Lindqvist", (await walls.GetBoulderSetterNamesAsync(h.WallId, Token))[w.BoulderId]);
    }

    [Fact]
    public async Task AReportedBoulder_HasNoCommentsForTheAppEither()
    {
        using var w = await WorldAsync();
        await w.CommentAsync(w.Sharing, "words");
        Assert.NotNull(await w.GetAsync(VisitorContentEndpoints.CommentsAsync, w.NewVisit(), w.BoulderId));
        await using (var db = w.Harness.CreateContext())
        {
            db.Add(new ContentReport { WallId = w.Harness.WallId, ReporterId = w.Sharing.Id, TargetKind = ReportTargetKind.Boulder, TargetId = w.BoulderId, TargetUserId = w.Hidden.Id });
            await db.SaveChangesAsync();
        }

        Assert.Null(await w.GetAsync(VisitorContentEndpoints.CommentsAsync, w.NewVisit(), w.BoulderId));
        Assert.Null(await w.GetAsync((wall, _, boulder, http, ct) => PublicVisitEndpoint.HandleAsync(wall, boulder, http, ct), w.NewVisit(), w.BoulderId));
    }

    [Fact]
    public async Task TheTabletInTheGym_NamesEverySetter_AlsoOnAPublicWall()
    {
        using var w = await WorldAsync(coSetter: true);
        var tablet = NSubstitute.Substitute.For<IKioskContext>();
        NSubstitute.SubstituteExtensions.Returns(tablet.IsKiosk, true);
        NSubstitute.SubstituteExtensions.Returns(tablet.KioskWallId, w.Harness.WallId);
        var (walls, _, log) = Services(w, tablet);

        Assert.Contains("Theodora Lindqvist", (await walls.GetBoulderSetterNamesAsync(w.Harness.WallId))[w.BoulderId]);
        Assert.Equal("Theodora Lindqvist", Assert.Single((await log.GetBoulderActivityAsync(w.BoulderId)).Items).User.Name);
    }

    /// <summary>The owner need not be a member, and gym members and former guests are talked about too.</summary>
    [Theory]
    [InlineData("owner")]
    [InlineData("gym member")]
    [InlineData("former guest")]
    public async Task PeopleAroundTheWall_AreNotNamedInAComment(string who)
    {
        using var w = await WorldAsync();
        var person = await MeProfileControllerTests.AddUserAsync(w.Harness, "quirin@test");
        await using (var db = w.Harness.CreateContext())
        {
            await db.Users.Where(u => u.Id == person.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.DisplayName, "Quirin Vogt"));
            var wall = await db.Walls.SingleAsync(x => x.Id == w.Harness.WallId);
            switch (who)
            {
                case "owner":
                    wall.OwnerId = person.Id;
                    break;
                case "gym member":
                    var gym = new Gym { Name = "Gym", Address = "Street 1", OwnerId = w.Harness.Owner.Id, IsHidden = true };
                    db.AddRange(gym, new GymMember { GymId = gym.Id, UserId = person.Id });
                    wall.GymId = gym.Id;
                    break;
                default:
                    db.Add(new WallFormerGuest { WallId = wall.Id, UserId = person.Id });
                    break;
            }

            await db.SaveChangesAsync();
        }

        await w.CommentAsync(w.Sharing, "ask Quirin, see https://example.org/quirin%20vogt and https://example.org/%2571uirin or https://example.org/topo");

        Assert.Equal("ask someone, see [removed] and [removed] or https://example.org/topo", Assert.Single((await GuestKit.BoulderAsync(w)).Comments).Text);
    }

    private static (WallService Walls, BoulderService Boulders, ActivityLogService Log) Services(VisitorContentWorld w, IKioskContext? session)
    {
        var h = w.Harness;
        VisitFixture.GoAnonymous(h);
        IDbContextFactory<Data.BlocwerkDbContext> factory = session is null ? h.DbContextFactory : VisitFixture.Stamped(h, session);
        return (
            new WallService(factory, h.CurrentUser, h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance, session),
            new BoulderService(factory, h.CurrentUser, h.ActivityLog, NullLogger<BoulderService>.Instance, session),
            new ActivityLogService(factory, h.CurrentUser, session));
    }

    // A member who does not share made the boulder yesterday; with a co-setter who does.
    private static async Task<VisitorContentWorld> WorldAsync(bool coSetter = false)
    {
        var w = await VisitorContentWorld.CreateAsync();
        await GuestKit.ShowCommentsFromAsync(w, DateTimeOffset.UtcNow.AddDays(-3));
        await using var db = w.Harness.CreateContext();
        await db.Users.Where(u => u.Id == w.Hidden.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.DisplayName, "Theodora Lindqvist"));
        await db.Boulders.ExecuteUpdateAsync(s => s.SetProperty(b => b.CreatedByUserId, w.Hidden.Id));
        await db.Walls.ExecuteUpdateAsync(s => s.SetProperty(x => x.ShareToken, Token));
        if (coSetter)
        {
            db.AddRange(
                new BoulderSetter { BoulderId = w.BoulderId, UserId = w.Hidden.Id },
                new BoulderSetter { BoulderId = w.BoulderId, UserId = w.Sharing.Id },
                new ActivityLogEntry { WallId = w.Harness.WallId, UserId = w.Hidden.Id, Type = ActivityType.BoulderCreated, BoulderId = w.BoulderId, Timestamp = Yesterday });
            await db.SaveChangesAsync();
        }

        return w;
    }
}
