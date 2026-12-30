// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using GymPage = Blocwerk.Web.Components.Pages.Gyms.GymPage;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The pages that add and change sections and boulders: who is offered what, and what a tap saves.</summary>
public sealed class SectionAddingPagesTests
{
    [Fact]
    public async Task AnEmptyGym_OffersItsTeamTheFirstSection_AndTellsAClimberNothing()
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus");
        var climber = await GymKit.AccountAsync(h, "climber");
        string? went = null;

        var toClimber = (await GymAsync(h, climber, gymId)).Html;
        Assert.DoesNotContain("first section", toClimber, StringComparison.Ordinal);
        Assert.DoesNotContain("gym-map-card", toClimber, StringComparison.Ordinal);
        var page = await GymAsync(h, owner, gymId, async open =>
        {
            var add = open.The<SectionAdd>();
            add.Name = " Slab ";
            await add.AddAsync();
            went = open.Navigation.Uri;
        });

        Assert.Contains("Add your first section", page.Html, StringComparison.Ordinal);
        var section = Assert.Single(await SectionKit.SectionsAs(h, owner).ListAsync(gymId));
        Assert.Equal("Slab", section.Name);
        Assert.EndsWith($"/gyms/{gymId}/sections/{section.Id}", went, StringComparison.Ordinal);
        var later = (await GymAsync(h, owner, gymId)).Html;
        Assert.DoesNotContain("Add your first section", later, StringComparison.Ordinal);
        Assert.Contains($"/gyms/{gymId}/manage-sections", later, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASection_IsRenamedClosedAndOpenedAgain_ByItsTeam_WhoFindsItOnTheGymsPage()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await SectionAsync(h, w.Moderator, w, async open =>
        {
            var manage = open.The<SectionManage>();
            manage.Name = "Big cave";
            await manage.RenameAsync();
            await manage.CloseAsync(true);
            Assert.Null(manage.Error);
        });

        var closed = await SectionKit.StoredAsync(h, w.SectionId);
        Assert.Equal(("Big cave", false), (closed.Name, closed.IsActive));
        Assert.Contains("Closed sections (1)", (await GymAsync(h, w.Moderator, w.GymId)).Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Closed sections", (await GymAsync(h, await GymKit.AccountAsync(h, "climber"), w.GymId)).Html, StringComparison.Ordinal);

        var page = await SectionAsync(h, w.Moderator, w, open => open.The<SectionManage>().CloseAsync(false));
        Assert.Contains("Open this section again", page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Add boulders", page.Html, StringComparison.Ordinal);
        Assert.True((await SectionKit.StoredAsync(h, w.SectionId)).IsActive);
    }

    [Fact]
    public async Task AClimber_IsOfferedToAdd_OnlyWhereTheGymLetsThem_AndNeverToManage()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        var off = (await SectionAsync(h, climber, w)).Html;
        var refused = (await AddPageAsync(h, climber, w)).Html;
        await SectionOpenEditingTests.SwitchAsync(h, w, true);
        var on = (await SectionAsync(h, climber, w)).Html;

        Assert.DoesNotContain("Add boulders", off, StringComparison.Ordinal);
        Assert.Contains(SectionBoulderService.NotAllowed.Replace("'", "&#x27;", StringComparison.Ordinal), refused, StringComparison.Ordinal);
        Assert.Contains("Add boulders", on, StringComparison.Ordinal);
        Assert.All([off, on], html => Assert.DoesNotContain("Change this section", html, StringComparison.Ordinal));
    }

    [Fact]
    public async Task BouldersAreAddedOneAfterTheOther_WithTheDayKept_AndASecondTapAddsNone()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await AddPageAsync(h, w.Moderator, w, async open =>
        {
            var (page, form) = (open.The<SectionBoulderAdd>(), open.The<SectionBoulderForm>());
            Assert.Equal(DateOnly.FromDateTime(DateTime.UtcNow), form.SetOn);
            await page.AddAsync();
            Assert.Empty(page.Added);

            form.SetOn = new DateOnly(2026, 12, 1);
            await form.PickColorAsync("red");
            await form.PickGradeAsync("6A");
            await Task.WhenAll(page.AddAsync(), page.AddAsync());
            Assert.Single(page.Added);
            Assert.Equal("Added: Red, 6A", page.Said);
            Assert.Equal((null, null, false), (form.Color, form.Grade, form.IsComplete));

            // The same again: what was just added is shown before the tap.
            await form.PickColorAsync("red");
            await form.PickGradeAsync("6A+");
            Assert.Equal(page.Added[0].Id, Assert.Single(page.Similar).Id);
            Assert.Null(page.Said);
            form.Name = "Dach";
            await page.AddAsync();
            Assert.Equal((2, 0, null), (page.Added.Count, page.Similar.Count, page.Error));
        });

        var added = (await SectionOpenEditingTests.As(h, w.Moderator).ListAsync(w.SectionId))!.Boulders.Where(b => b.Id != w.BoulderId).ToList();
        Assert.Equal([("Dach", "6A+"), ("Red", "6A")], added.Select(b => (b.Name, b.Grade)));
        Assert.All(added, b => Assert.Equal(new DateOnly(2026, 12, 1), b.SetOn));
    }

    [Fact]
    public async Task AClimberWhoAdds_IsNotTakenForTheSetter_NoDayIsFilledIn()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await SectionOpenEditingTests.SwitchAsync(h, w, true);

        var page = await AddPageAsync(h, await GymKit.AccountAsync(h, "climber"), w, open =>
        {
            Assert.Null(open.The<SectionBoulderForm>().SetOn);
            return Task.CompletedTask;
        });

        Assert.Contains("Set on, if you know", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Editing_KeepsAGradeNobodyPicked_AlsoInTheOtherScale()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var boulder = await SectionOpenEditingTests.As(h, w.Moderator).AddAsync(w.SectionId, new SectionBoulderInput("6A", "red", Rule: "No arete"));
        await EditPageAsync(h, w.Moderator, w.GymId, boulder.Id, async open =>
        {
            var form = open.The<SectionBoulderForm>();
            Assert.Equal((null, "No arete"), (form.Name, form.Rule));
            form.SwitchScale(false);
            await form.PickColorAsync("blue");
            await open.The<SectionBoulderEdit>().SaveAsync();
            Assert.EndsWith($"/gyms/{w.GymId}/boulders/{boulder.Id}", open.Navigation.Uri, StringComparison.Ordinal);
        });

        var after = (await SectionOpenEditingTests.As(h, w.Moderator).GetAsync(boulder.Id))!.Boulder;
        Assert.Equal(("Blue", "6A", "blue", "No arete"), (after.Name, after.Grade, after.HoldColor, after.Rule));
    }

    [Fact]
    public async Task AClimber_EditsOnlyTheirOwn_WithoutTheGrade()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await SectionOpenEditingTests.SwitchAsync(h, w, true);
        var climber = await GymKit.AccountAsync(h, "climber");
        var own = await SectionOpenEditingTests.As(h, climber).AddAsync(w.SectionId, new SectionBoulderInput("6A", "red"));

        Assert.Contains("Boulder not found.", (await EditPageAsync(h, climber, w.GymId, w.BoulderId)).Html, StringComparison.Ordinal);
        var page = (await EditPageAsync(h, climber, w.GymId, own.Id)).Html;
        Assert.Contains("The gym's team decides the grade", page, StringComparison.Ordinal);
        Assert.DoesNotContain("grade-pad", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABoulderIsMarkedAsGone_AndTheTeamBringsBackAllOfThatClimbers_KnowingHowMany_NotWho()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await SectionOpenEditingTests.SwitchAsync(h, w, true);
        var climber = await GymKit.AccountAsync(h, "Quintessa");
        var next = await SectionKit.BoulderAsync(h, w);
        await SectionOpenEditingTests.As(h, climber).ArchiveAsync(next);
        var page = await BoulderAsync(h, climber, w, open => open.The<SectionBoulderActions>().ArchiveAsync());
        Assert.Contains("gone from the wall", page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Bring", (await BoulderAsync(h, climber, w)).Html, StringComparison.Ordinal);

        var team = await BoulderAsync(h, w.Moderator, w, async open =>
        {
            var actions = open.The<SectionBoulderActions>();
            await actions.BringBackAllAsync();
            Assert.Equal((null, "2 boulders brought back."), (actions.Error, actions.Said));
        });

        Assert.Contains("Bring back 2 this climber marked as gone", team.Html, StringComparison.Ordinal);
        Assert.DoesNotContain(climber.Id.ToString(), team.State(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(climber.Name, team.Html, StringComparison.Ordinal);
        Assert.Equal(2, (await SectionOpenEditingTests.As(h, climber).ListAsync(w.SectionId))!.Boulders.Count);
    }

    [Fact]
    public async Task AReset_CanBeUndoneOnTheSection_AndAnEmptyArchiveIsNotOffered()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await SectionKit.BoulderAsync(h, w);
        const string archive = "Boulders that stood here before", undo = "Undo the last reset";
        var before = await SectionAsync(h, w.Moderator, w, open => open.The<SectionManage>().ResetAsync());
        Assert.DoesNotContain(archive, before.Html, StringComparison.Ordinal);
        Assert.DoesNotContain(undo, before.Html, StringComparison.Ordinal);

        var climber = (await SectionAsync(h, await GymKit.AccountAsync(h, "climber"), w)).Html;
        Assert.Contains(archive, climber, StringComparison.Ordinal);
        Assert.DoesNotContain(undo, climber, StringComparison.Ordinal);

        var after = await SectionAsync(h, w.Moderator, w, async open =>
        {
            var manage = open.The<SectionManage>();
            Assert.Equal(2, manage.Section.LastReset!.Boulders);
            await manage.UndoResetAsync(manage.Section.LastReset);
            Assert.Equal((null, "2 boulders brought back."), (manage.Error, manage.Said));
        });
        Assert.Contains(undo, after.Html, StringComparison.Ordinal);
        Assert.Equal(2, (await SectionOpenEditingTests.As(h, w.Moderator).ListAsync(w.SectionId))!.Boulders.Count);
        Assert.Equal("Bring back the boulder that went with the last reset? What was added since then stays.", SectionManage.UndoResetQuestion(1));
    }

    [Fact]
    public async Task TheSwitch_IsInTheSettings_ForAdminsOnly()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var given = new Dictionary<string, object?> { [nameof(GymSettings.GymId)] = w.GymId };
        var asModerator = await GymPageKit.RenderAsync<GymSettings>(h, w.Moderator, $"gyms/{w.GymId}/settings", given);
        var asAdmin = await GymPageKit.RenderAsync<GymSettings>(h, w.Owner, $"gyms/{w.GymId}/settings", given, whileOpen: open => open.The<GymClimbersSwitch>().SetAsync(true));

        Assert.DoesNotContain("Climbers can add boulders", asModerator.Html, StringComparison.Ordinal);
        Assert.Contains("can add up to 20 boulders a day", asAdmin.Html, StringComparison.Ordinal);
        Assert.Matches(@"mark any boulder as gone, up to\s+40 a day", asAdmin.Html);
        Assert.True((await GymKit.ServiceAs(h, w.Owner).GetAsync(w.GymId))!.ClimbersAddBoulders);
    }

    [Fact]
    public async Task WhenOneClimberMarksMany_TheTeamIsToldOnce_AndNotWho()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await SectionOpenEditingTests.SwitchAsync(h, w, true);
        var push = Substitute.For<IPushNotificationService>();
        var climber = await GymKit.AccountAsync(h, "climber");
        var ids = new List<Guid>();
        for (var i = 0; i < SectionLimits.ArchivedNotice + 2; i++)
        {
            ids.Add(await SectionKit.BoulderAsync(h, w));
        }

        await MarkAllAsync(climber);
        await SectionOpenEditingTests.As(h, w.Moderator).BringBackAllAsync(ids[0]);
        await MarkAllAsync(w.Moderator);

        Assert.Equal(20, SectionLimits.ArchivedNotice);
        await push.ReceivedWithAnyArgs(1).NotifyManyArchivedAsync(default, default, default, default!);
        await push.Received(1).NotifyManyArchivedAsync(
            w.GymId,
            ids[SectionLimits.ArchivedNotice - 1],
            SectionLimits.ArchivedNotice,
            Arg.Is<IReadOnlyCollection<Guid>>(team => team.Order().SequenceEqual(new[] { w.Owner.Id, w.Moderator.Id }.Order())));

        async Task MarkAllAsync(User who)
        {
            var current = Substitute.For<ICurrentUserService>();
            current.GetCurrentUserAsync().Returns(who);
            var service = new SectionBoulderService(h.DbContextFactory, current, NullLogger<SectionBoulderService>.Instance, push: push);
            foreach (var id in ids)
            {
                await service.ArchiveAsync(id);
            }
        }
    }

    private static Task<GymPageKit> GymAsync(WallTestHarness h, User who, Guid gymId, Func<GymPageKit, Task>? whileOpen = null) =>
        GymPageKit.RenderAsync<GymPage>(h, who, $"gyms/{gymId}", new() { [nameof(GymPage.GymId)] = gymId }, whileOpen: whileOpen);

    private static Task<GymPageKit> SectionAsync(WallTestHarness h, User who, SectionWorld w, Func<GymPageKit, Task>? whileOpen = null) =>
        InSectionAsync<SectionPage>(h, who, w, string.Empty, whileOpen);

    private static Task<GymPageKit> AddPageAsync(WallTestHarness h, User who, SectionWorld w, Func<GymPageKit, Task>? whileOpen = null) =>
        InSectionAsync<SectionBoulderAdd>(h, who, w, "/add", whileOpen);

    private static Task<GymPageKit> InSectionAsync<TPage>(WallTestHarness h, User who, SectionWorld w, string rest, Func<GymPageKit, Task>? whileOpen)
        where TPage : IComponent =>
        GymPageKit.RenderAsync<TPage>(
            h, who, $"gyms/{w.GymId}/sections/{w.SectionId}{rest}", new() { ["GymId"] = w.GymId, ["SectionId"] = w.SectionId }, whileOpen: whileOpen);

    private static Task<GymPageKit> BoulderAsync(WallTestHarness h, User who, SectionWorld w, Func<GymPageKit, Task>? whileOpen = null) =>
        GymPageKit.RenderAsync<SectionBoulderPage>(
            h, who, $"gyms/{w.GymId}/boulders/{w.BoulderId}", new() { ["GymId"] = w.GymId, ["BoulderId"] = w.BoulderId }, whileOpen: whileOpen);

    private static Task<GymPageKit> EditPageAsync(WallTestHarness h, User who, Guid gymId, Guid boulderId, Func<GymPageKit, Task>? whileOpen = null) =>
        GymPageKit.RenderAsync<SectionBoulderEdit>(
            h, who, $"gyms/{gymId}/boulders/{boulderId}/edit", new() { ["GymId"] = gymId, ["BoulderId"] = boulderId }, whileOpen: whileOpen);
}
