// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The yes to being named in gyms: stored apart from the one for public walls, and neither stands for the other.</summary>
public sealed class GymSharingConsentTests
{
    [Fact]
    public async Task AYesToPublicWalls_IsNone_ToGyms()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (anna, reader) = (await GymSectionNamesTests.PersonAsync(h, "Anna Berg"), await GymSectionNamesTests.PersonAsync(h, "reader"));
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == anna.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.SharesInfoOnPublicWalls, true).SetProperty(u => u.SharedInfoBefore, true));
        }

        var hers = new ClimberKit(h, anna);
        await hers.Comments.AddCommentAsync(w.BoulderId, "Nice one");
        var clip = await hers.AddVideoAsync(w.BoulderId);
        await ClimberKit.ConvertedAsync(h);

        // There under a made-up name, not left out: nobody has read her real name in a gym.
        var kit = new ClimberKit(h, reader);
        var comment = Assert.Single((await kit.Comments.GetCommentsAsync(w.BoulderId)).Items);
        Assert.NotEqual("Anna Berg", comment.User.Name);
        Assert.Empty(await kit.Videos.GetVideosAsync(w.BoulderId));
        Assert.Null(await kit.Videos.GetThumbnailAsync(clip.Id));
    }

    [Fact]
    public async Task TheTwoSwitches_LeaveEachOtherAlone_AndHavingSharedStays()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var service = MeProfileControllerTests.RealCurrentUser(h, h.Owner);

        await service.SetSharesInfoOnPublicWallsAsync(true);
        Assert.Equal((true, true, false, false), await StoredAsync(h, h.Owner.Id));

        await service.SetSharesInfoInGymsAsync(true);
        await service.SetSharesInfoOnPublicWallsAsync(false);
        Assert.Equal((false, true, true, true), await StoredAsync(h, h.Owner.Id));

        await service.SetSharesInfoInGymsAsync(false);
        Assert.Equal((false, true, false, true), await StoredAsync(h, h.Owner.Id));
    }

    [Fact]
    public void TheDeviceRoute_ReadsEachSwitchByItsOwnField()
    {
        var walls = ProfilePatch.Parse(Json("""{ "sharesInfoOnPublicWalls": true }""")).Patch!;
        var gyms = ProfilePatch.Parse(Json("""{ "sharesInfoInGyms": true }""")).Patch!;

        Assert.Equal((true, null), (walls.SharesInfoOnPublicWalls, walls.SharesInfoInGyms));
        Assert.Equal((null, true), (gyms.SharesInfoOnPublicWalls, gyms.SharesInfoInGyms));
        Assert.NotNull(ProfilePatch.Parse(Json("""{ "sharesInfoInGyms": null }""")).Error);
        Assert.True(MeProfileResponse.From(new User { Identifier = "a@test", SharesInfoInGyms = true }, appleLinked: false).SharesInfoInGyms);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task TwoAccountsBecomeOne_HavingSharedIsKept_AndTheYesIsTheTargetsOwn(bool source, bool target)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        var (from, to) = (await h.AddMemberAsync("from@test", WallRole.Member), await h.AddMemberAsync("to@test", WallRole.Member));
        await using (var db = h.CreateContext())
        {
            foreach (var (id, shares) in new[] { (from.Id, source), (to.Id, target) })
            {
                await db.Users.Where(u => u.Id == id)
                    .ExecuteUpdateAsync(s => s.SetProperty(u => u.SharesInfoInGyms, shares).SetProperty(u => u.SharedInfoInGymsBefore, shares));
            }
        }

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(from.Id, to.Id);

        Assert.Equal((false, false, target, source || target), await StoredAsync(h, to.Id));
    }

    [Fact]
    public async Task AnErasure_ClearsBoth()
    {
        using var h = new WallTestHarness();
        var fixture = await DeletionFixture.CreateAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == fixture.LeaverId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.SharesInfoInGyms, true).SetProperty(u => u.SharedInfoInGymsBefore, true));
        }

        Assert.True(await fixture.Service.DeleteAsync(fixture.LeaverId));

        Assert.Equal((false, false, false, false), await StoredAsync(h, fixture.LeaverId));
    }

    [Fact]
    public void NothingReadsTheSetting_OutsideItsOwnCode()
    {
        const string refused = "public Task SetSharesInfoInGymsAsync(bool shares) => throw NotSupported();";
        var allowed = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["src/Blocwerk.Core/Entities/User.cs"] = ["public bool SharesInfoInGyms { get; set; }"],
            ["src/Blocwerk.Core/Gyms/GymSharingConsent.cs"] = ["PublicSharingConsent.Showable(db, users).Where(u => u.SharesInfoInGyms && !u.HiddenInGyms);"],
            ["src/Blocwerk.Core/Abstractions/ICurrentUserService.cs"] = ["Task SetSharesInfoInGymsAsync(bool shares);"],
            ["src/Blocwerk.Authentication/Services/CurrentUserService.GymSharing.cs"] =
            [
                "public async Task SetSharesInfoInGymsAsync(bool shares)",
                "dbUser.SharedInfoInGymsBefore |= shares || dbUser.SharesInfoInGyms;", "dbUser.SharesInfoInGyms = shares;",
            ],
            ["src/Blocwerk.Authentication/Services/CurrentUserService.ShownAs.cs"] =
            [
                "dbUser.SharedInfoInGymsBefore |= answer == ShownAs.Name || dbUser.SharesInfoInGyms;",
                "dbUser.SharesInfoInGyms = answer == ShownAs.Name;",
            ],
            ["src/Blocwerk.Core/Public/OwnSharingAnswer.cs"] =
            [
                "public static ShownAs InGyms(User user) => Of(user.SharesInfoInGyms, user.HiddenInGyms, UnnamedInGyms(user));",
                "public static bool AllowsMadeUpInGyms(User user) => !user.SharedInfoInGymsBefore && !user.SharesInfoInGyms;",
            ],
            ["src/Blocwerk.Core/Services/AccountMergeService.Hidden.cs"] =
            [
                ".SetProperty(u => u.SharedInfoInGymsBefore, u => u.SharedInfoInGymsBefore || u.SharesInfoInGyms)",
                ".SetProperty(u => u.SharesInfoInGyms, false));",
            ],
            ["src/Blocwerk.Core/Capture/CaptureActingUser.cs"] = [refused],
            ["src/Blocwerk.Web/State/RedetectActingUser.cs"] = [refused],
            ["src/Blocwerk.Web/Endpoints/DevOwnerCurrentUserService.cs"] = [refused],
            ["src/Blocwerk.Core/Feed/Social/UserProfileFeedMapper.cs"] = ["nameof(User.SharesInfoInGyms),"],
            ["src/Blocwerk.Core/Services/AccountDeletionService.Erase.cs"] = ["user.SharesInfoInGyms = false;"],
            ["src/Blocwerk.Web/Controllers/MeProfileResponse.cs"] = ["bool SharesInfoInGyms,", "user.SharesInfoInGyms,"],
            ["src/Blocwerk.Web/Controllers/MeProfileController.cs"] =
                ["if (patch.SharesInfoInGyms is { } sharesInGyms)", "await currentUser.SetSharesInfoInGymsAsync(sharesInGyms);"],
            ["src/Blocwerk.Web/Controllers/ProfilePatch.cs"] =
            [
                "bool? SharesInfoInGyms,", "\"sharesInfoInGyms\" => ReadSharesInfoInGyms(patch, property.Value),",
                "private static (ProfilePatch? Patch, string? Error) ReadSharesInfoInGyms(ProfilePatch patch, JsonElement value) =>",
                "? (patch with { SharesInfoInGyms = value.GetBoolean() }, null)",
                "or { SharesInfoInGyms: not null, ShownInGyms: not null };",
            ],
        };

        Assert.Empty(PublicSharingSettingTests.OtherLinesNaming("SharesInfoInGyms", allowed));
    }

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static async Task<(bool Walls, bool WallsBefore, bool Gyms, bool GymsBefore)> StoredAsync(WallTestHarness h, Guid userId)
    {
        await using var db = h.CreateContext();
        var u = await db.Users.IgnoreQueryFilters().SingleAsync(x => x.Id == userId);
        return (u.SharesInfoOnPublicWalls, u.SharedInfoBefore, u.SharesInfoInGyms, u.SharedInfoInGymsBefore);
    }
}
