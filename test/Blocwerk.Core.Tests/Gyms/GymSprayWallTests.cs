// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Text.RegularExpressions;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Pages.Walls;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using GymPage = Blocwerk.Web.Components.Pages.Gyms.GymPage;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// A gym's wall is public, so one comes into being only by somebody who runs the gym creating it as its owner, with
/// every point of the checklist confirmed; nothing else puts a wall into a gym.
/// </summary>
public sealed partial class GymSprayWallTests
{
    private static readonly PublicWallChecklist Confirmed = new(true, true, true);

    [Theory]
    [InlineData(GymRole.Admin)]
    [InlineData(GymRole.Moderator)]
    public async Task WhoeverRunsTheGym_AddsAWall_OwnsIt_AndItIsPublicWithItsAuditEntry(GymRole role)
    {
        using var h = new WallTestHarness();
        var (maintainer, reader) = (await GymKit.AccountAsync(h, "maintainer"), await GymKit.AccountAsync(h, "reader"));
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (maintainer, role));
        var key = Guid.NewGuid();

        var wall = await AddAsync(h, maintainer, gymId, Confirmed, key: key);
        await AddAsync(h, maintainer, gymId, Confirmed, key: key);

        await using var db = h.CreateContext();
        var stored = await db.Walls.IgnoreQueryFilters().AsNoTracking().SingleAsync();
        Assert.Equal((key, (Guid?)gymId, maintainer.Id), (stored.Id, stored.GymId, stored.OwnerId));
        Assert.Equal([wall.Id], (await GymKit.ServiceAs(h, reader).WallsAsync(gymId)).Select(w => w.Id));
        var entry = Assert.Single(await db.ActivityLog.IgnoreQueryFilters().Where(a => a.Type == ActivityType.WallMadePublic).ToListAsync());
        Assert.Equal((wall.Id, maintainer.Id), (entry.WallId, entry.UserId));
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public async Task EachPointOfTheChecklist_IsNeededOnItsOwn(bool visitors, bool photos, bool setters)
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h);

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => AddAsync(h, owner, gymId, new(visitors, photos, setters)));

        Assert.Equal(PublicWallService.ChecklistRefusal, refused.Message);
        await NoWallAsync(h);
    }

    [Fact]
    public async Task NobodyElse_AddsOne_NorIntoAHiddenGym_NorWithPublicWallsOff()
    {
        using var h = new WallTestHarness();
        var (stranger, suspended) = (await GymKit.AccountAsync(h, "stranger"), await GymKit.AccountAsync(h, "suspended", suspended: true));
        var appAdmin = await GymKit.AccountAsync(h, "app-admin", appAdmin: true);
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus", (suspended, GymRole.Admin));
        var (_, otherOwner) = await GymKit.GymAsync(h, "Other");

        foreach (var who in new[] { stranger, suspended, otherOwner, appAdmin })
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => AddAsync(h, who, gymId, Confirmed));
        }

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => AddAsync(h, owner, Guid.NewGuid(), Confirmed));
        Assert.Equal(GymWallPlacement.SwitchedOff, (await Assert.ThrowsAsync<UserFacingException>(() => AddAsync(h, owner, gymId, Confirmed, PublicWallsSwitch.Off))).Message);
        await GymKit.HideAsync(h, gymId);
        Assert.Equal(GymWallPlacement.HiddenGym, (await Assert.ThrowsAsync<UserFacingException>(() => AddAsync(h, owner, gymId, Confirmed))).Message);
        await NoWallAsync(h);
    }

    [Fact]
    public async Task TheForm_IsForTheGymsPeople_AndCreatesNothingBeforeEveryPointIsConfirmed()
    {
        using var h = new WallTestHarness();
        var (moderator, stranger) = (await GymKit.AccountAsync(h, "mod"), await GymKit.AccountAsync(h, "stranger"));
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (moderator, GymRole.Moderator));
        var (path, route) = ($"gyms/{gymId}/walls/create", new Dictionary<string, object?> { [nameof(WallCreate.GymId)] = gymId });
        var walls = Substitute.For<IWallService>();
        walls.CreateFromFormAsync(default, default!, default, default, default, default, default, default, default)
            .ReturnsForAnyArgs(new Wall { Id = Guid.NewGuid(), Name = "Spray" });

        Assert.Contains("Gym not found", (await GymPageKit.RenderAsync<WallCreate>(h, stranger, path, route, walls: walls)).Html, StringComparison.Ordinal);
        var home = await GymPageKit.RenderAsync<WallCreate>(h, moderator, "walls/create", walls: walls);
        Assert.DoesNotContain("Confirm each point", home.Html, StringComparison.Ordinal);

        var kit = await GymPageKit.RenderAsync<WallCreate>(h, moderator, path, route, walls: walls);
        Assert.Contains("Add a wall to Blockhaus", kit.Html, StringComparison.Ordinal);
        Assert.Contains("wall is always public", kit.Html, StringComparison.Ordinal);
        Assert.Matches(@"You can take it out of\s+the gym while your account", kit.Html);
        var page = kit.The<WallCreate>();
        SetName(page, "Spray");
        foreach (var point in new[] { "visitorsSee", "photosLookedOver", "settersAgreed" })
        {
            await SubmitAsync(page);
            Assert.Empty(walls.ReceivedCalls());
            Field(point).SetValue(page, true);
        }

        await SubmitAsync(page);
        await walls.Received(1).CreateFromFormAsync(
            Arg.Any<Guid>(), Arg.Is("Spray"), Arg.Any<string?>(), Arg.Is(0), Arg.Is<byte[]?>(b => b == null), Arg.Is<string?>(c => c == null), Arg.Is(true),
            Arg.Any<CancellationToken>(), Arg.Is(new GymWallPlacement(gymId, Confirmed)));
    }

    [Fact]
    public async Task WhatWasConfirmedForOneGym_DoesNotCountForTheNext()
    {
        using var h = new WallTestHarness();
        var moderator = await GymKit.AccountAsync(h, "mod");
        var (first, _) = await GymKit.GymAsync(h, "Blockhaus", (moderator, GymRole.Moderator));
        var (second, _) = await GymKit.GymAsync(h, "Other", (moderator, GymRole.Moderator));
        var kit = await GymPageKit.RenderAsync<WallCreate>(h, moderator, $"gyms/{first}/walls/create", new() { [nameof(WallCreate.GymId)] = first });
        var page = kit.The<WallCreate>();
        string[] points = ["visitorsSee", "photosLookedOver", "settersAgreed"];
        foreach (var point in points)
        {
            Field(point).SetValue(page, true);
        }

        await ParametersSetAsync(page);
        Assert.All(points, p => Assert.Equal(true, Field(p).GetValue(page)));

        typeof(WallCreate).GetProperty(nameof(WallCreate.GymId))!.SetValue(page, second);
        await ParametersSetAsync(page);
        Assert.All(points, p => Assert.Equal(false, Field(p).GetValue(page)));
    }

    [Fact]
    public async Task TheGymsPage_OffersIt_OnlyToThePeopleWhoRunTheGym()
    {
        using var h = new WallTestHarness();
        var (moderator, stranger) = (await GymKit.AccountAsync(h, "mod"), await GymKit.AccountAsync(h, "stranger"));
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (moderator, GymRole.Moderator));
        var link = $"href=\"/gyms/{gymId}/walls/create\"";
        async Task<string> PageAsync(User who, PublicWallsSwitch on) =>
            (await GymPageKit.RenderAsync<GymPage>(h, who, $"gyms/{gymId}", new() { [nameof(GymPage.GymId)] = gymId }, on)).Html;

        Assert.Contains(link, await PageAsync(moderator, PublicWallsSwitch.On), StringComparison.Ordinal);
        Assert.DoesNotContain(link, await PageAsync(stranger, PublicWallsSwitch.On), StringComparison.Ordinal);
        Assert.DoesNotContain(link, await PageAsync(moderator, PublicWallsSwitch.Off), StringComparison.Ordinal);
        await GymKit.HideAsync(h, gymId);
        Assert.DoesNotContain(link, await PageAsync(moderator, PublicWallsSwitch.On), StringComparison.Ordinal);
    }

    /// <summary>Every place that sets a member called GymId, with whose it is. A wall's is set in one place; a new line here needs a reason.</summary>
    [Fact]
    public void NothingElsePutsAWallIntoAGym()
    {
        string[] known =
        [
            "src/Blocwerk.Core/Access/PublicWalls.cs", // clears it: a wall taken out of its gym
            "src/Blocwerk.Core/Attention/AttentionService.Approvals.cs", // names the gym of a list entry, nothing saved
            "src/Blocwerk.Core/Attention/AttentionService.People.cs", // the same, for a claim
            "src/Blocwerk.Core/Attention/AttentionService.Reports.cs", // the same, for a report
            "src/Blocwerk.Core/Attention/AttentionService.Walls.cs", // the same, for a disputed grade in a section
            "src/Blocwerk.Core/Gyms/GymAccountChanges.cs", // log entries and maintainers
            "src/Blocwerk.Core/Gyms/GymAscentService.cs", // a climb logged by grade
            "src/Blocwerk.Core/Gyms/GymBarAccounts.cs", // a bar
            "src/Blocwerk.Core/Gyms/GymBarService.TakeDown.cs", // the log entry about it, no wall
            "src/Blocwerk.Core/Gyms/GymBarService.cs", // a bar and log entries
            "src/Blocwerk.Core/Gyms/GymSectionAdding.cs", // a new section, which is no wall
            "src/Blocwerk.Core/Gyms/Map/GymMapBoulderWrites.cs", // a log entry about a removed section's boulders
            "src/Blocwerk.Core/Gyms/Map/GymMapService.Publish.cs", // a map version and a log entry
            "src/Blocwerk.Core/Gyms/Map/GymMapService.cs", // where a gym's map stands
            "src/Blocwerk.Core/Gyms/GymPreferenceService.cs", // a star and a remembered filter, no wall
            "src/Blocwerk.Core/Gyms/GymClaimService.Admin.cs", // a maintainer and the claim's gym
            "src/Blocwerk.Core/Gyms/GymClaimService.cs", // the claim's gym
            "src/Blocwerk.Core/Gyms/GymRequestService.Admin.cs", // a maintainer and the request's gym
            "src/Blocwerk.Core/Gyms/GymSectionService.cs", // a log entry
            "src/Blocwerk.Core/Gyms/Levels/GymGradeLevelService.cs", // a new level of the gym's table, no wall
            "src/Blocwerk.Core/Gyms/GymService.Invitations.cs", // an invitation and a maintainer
            "src/Blocwerk.Core/Gyms/GymService.Members.cs", // a maintainer and a log entry
            "src/Blocwerk.Core/Gyms/GymService.Create.cs", // a new gym's first maintainer
            "src/Blocwerk.Core/Gyms/GymWallPlacement.cs", // the one place for a wall
            "src/Blocwerk.Core/Gyms/GymWallService.cs", // a log entry
            "src/Blocwerk.Core/Gyms/Map/GymPlanPictureService.cs", // a picture a floor is traced from
            "src/Blocwerk.Core/Gyms/Plan/SectionArchiving.cs", // a log entry about a reset
            "src/Blocwerk.Core/Gyms/Removal/GymRemoval.cs", // the log entry about a deleted gym; walls only leave
            "src/Blocwerk.Core/Gyms/SectionArchiveLog.cs", // a log entry: who marked a boulder as gone
            "src/Blocwerk.Core/Gyms/SectionBoulderService.BringBackAll.cs", // a log entry
            "src/Blocwerk.Core/Gyms/SectionBoulderService.UndoReset.cs", // a log entry
            "src/Blocwerk.Core/Gyms/SectionPlaces.cs", // a projection to name a section, never saved
            "src/Blocwerk.Core/Runners/GpuRunnerService.Gym.cs", // which gym a runner was made for
            "src/Blocwerk.Core/Services/ContentReportService.cs", // a report about a gym
            "src/Blocwerk.Core/Services/ContentReportTarget.cs", // the same, a default value
            "src/Blocwerk.Core/Services/ContentReportView.cs", // the same, as shown
            "src/Blocwerk.Core/Services/SessionService.Grades.cs", // a past session in a gym
            "src/Blocwerk.Core/Services/SessionService.Logging.cs", // a past session opened for logging in a gym
            "src/Blocwerk.Core/Services/SessionService.cs", // a session in a gym
            "src/Blocwerk.Core/Services/Sessions/SessionAutoStart.cs", // a session in a gym
            "src/Blocwerk.Core/Services/WallQueryExtensions.cs", // a projection that copies the stored value, never saved
            "src/Blocwerk.Web/Components/Pages/Gyms/GymMapPart.Shown.cs", // the gym whose page is shown, never saved
            "src/Blocwerk.Web/Components/Pages/Public/PublicGymPages.razor.cs", // the gym whose page is shown, never saved
            "src/Blocwerk.Web/Controllers/MeResponses.cs", // a field of an answer
        ];
        var root = FeedBulkSiteScanner.RepoRoot();
        var found = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
            .Select(f => (Path: Path.GetRelativePath(root, f).Replace('\\', '/'), Full: f))
            .Where(f => !f.Path.Contains("/Migrations/", StringComparison.Ordinal) && !f.Path.Contains("/obj/", StringComparison.Ordinal))
            .Where(f => File.ReadLines(f.Full).Any(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal) && Setter().IsMatch(l)))
            .Select(f => f.Path).Order(StringComparer.Ordinal);

        Assert.Equal(known.Order(StringComparer.Ordinal), found);
    }

    // An assignment or initialiser, a bulk update, and the column by its name in a statement.
    [GeneratedRegex(@"(?<!\w)GymId\s*=(?![=>""])|SetProperty\([^,]*\.GymId\b|""GymId""\s*=")]
    private static partial Regex Setter();

    private static Task ParametersSetAsync(WallCreate page) =>
        (Task)typeof(WallCreate).GetMethod("OnParametersSetAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, [])!;

    private static Task<Wall> AddAsync(
        WallTestHarness h, User who, Guid gymId, PublicWallChecklist confirmed, PublicWallsSwitch? publicWalls = null, Guid? key = null)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        var service = new WallService(
            h.DbContextFactory, current, h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance, publicWalls: publicWalls ?? PublicWallsSwitch.On);
        return service.CreateFromFormAsync(key ?? Guid.NewGuid(), "Spray", null, 30, null, null, false, default, new GymWallPlacement(gymId, confirmed));
    }

    private static async Task NoWallAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        Assert.False(await db.Walls.IgnoreQueryFilters().AnyAsync());
    }

    private static FieldInfo Field(string name) => typeof(WallCreate).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;

    private static void SetName(WallCreate page, string name)
    {
        var model = Field("_model").GetValue(page)!;
        model.GetType().GetProperty("Name")!.SetValue(model, name);
    }

    private static Task SubmitAsync(WallCreate page) =>
        (Task)typeof(WallCreate).GetMethod("Submit", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, [])!;
}
