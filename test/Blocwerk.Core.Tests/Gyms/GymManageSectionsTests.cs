// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Pages.Gyms;
using NSubstitute;
using GymPage = Blocwerk.Web.Components.Pages.Gyms.GymPage;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The page with all sections of a gym: its team adds, renames, closes and opens them there, nobody else sees any.</summary>
public sealed class GymManageSectionsTests
{
    [Fact]
    public async Task TheTeam_AddsSectionsInARow_AndStaysOnThePage()
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus");
        await PageAsync(h, owner, gymId, async open =>
        {
            var before = open.Navigation.Uri;
            var add = open.The<SectionAdd>();
            foreach (var name in new[] { "Slab", "Cave" })
            {
                add.Name = name;
                await add.AddAsync();
                Assert.Null(add.Error);
                Assert.Empty(add.Name);
                Assert.Contains($"{name} is added.", open.HtmlNow(), StringComparison.Ordinal);
            }

            Assert.Equal(before, open.Navigation.Uri);
            Assert.Contains("aria-label=\"Open\"", open.HtmlNow(), StringComparison.Ordinal);
            Assert.DoesNotContain("aria-label=\"Closed\"", open.HtmlNow(), StringComparison.Ordinal);
        });

        Assert.Equal(["Cave", "Slab"], (await SectionKit.SectionsAs(h, owner).ListAsync(gymId)).Select(s => s.Name));
    }

    [Fact]
    public async Task ASection_IsRenamedClosedAndOpenedAgain_InItsRow()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await PageAsync(h, w.Moderator, w.GymId, async open =>
        {
            Assert.DoesNotContain("section-rename", open.HtmlNow(), StringComparison.Ordinal);
            await open.TapAsync<GymManageSections>(p => p.ToggleAsync(w.SectionId));
            var manage = open.The<SectionManage>();
            manage.Name = "Big cave";
            await manage.RenameAsync();
            await manage.CloseAsync(true);
            Assert.Null(manage.Error);
            Assert.Contains("aria-label=\"Closed\"", open.HtmlNow(), StringComparison.Ordinal);
            Assert.Contains("Open this section again", open.HtmlNow(), StringComparison.Ordinal);
            Assert.False((await SectionKit.StoredAsync(h, w.SectionId)).IsActive);
        });
        await PageAsync(h, w.Moderator, w.GymId, async open =>
        {
            await open.TapAsync<GymManageSections>(p => p.ToggleAsync(w.SectionId));
            await open.The<SectionManage>().CloseAsync(false);
        });

        var stored = await SectionKit.StoredAsync(h, w.SectionId);
        Assert.Equal(("Big cave", true), (stored.Name, stored.IsActive));
    }

    [Fact]
    public async Task ARow_FoldsAgain_WhenItIsTappedTwice()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await PageAsync(h, w.Moderator, w.GymId, async open =>
        {
            await open.TapAsync<GymManageSections>(p => p.ToggleAsync(w.SectionId));
            Assert.Contains("aria-expanded=\"true\"", open.HtmlNow(), StringComparison.Ordinal);
            await open.TapAsync<GymManageSections>(p => p.ToggleAsync(w.SectionId));
            Assert.DoesNotContain("aria-expanded=\"true\"", open.HtmlNow(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task AClimber_ReadsAMissingGym_AndGetsNoLinkToThePage()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");

        var page = await PageAsync(h, climber, w.GymId);
        var gym = await GymPageKit.RenderAsync<GymPage>(h, climber, $"gyms/{w.GymId}", new() { ["GymId"] = w.GymId });

        Assert.Contains("Gym not found.", page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Add a section", page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("manage-sections", gym.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheNextName_TypedWhileTheLastOneIsSaved_Stays()
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus");
        var saved = new TaskCompletionSource<GymSectionView>();
        var sections = Substitute.For<IGymSectionService>();
        sections.ListAsync(gymId).Returns([]);
        sections.AddAsync(gymId, "Slab").Returns(saved.Task);
        await GymPageKit.RenderAsync<GymManageSections>(h, owner, "gyms", new() { ["GymId"] = gymId }, sections: sections, whileOpen: async open =>
        {
            var add = open.The<SectionAdd>();
            add.Name = "Slab";
            var adding = add.AddAsync();
            add.Name = "Cave";
            await add.AddAsync();
            saved.SetResult(new GymSectionView(Guid.NewGuid(), "Slab", false, 0));
            await adding;
            Assert.Equal("Cave", add.Name);
            Assert.Null(add.Error);
        });

        await sections.Received(1).AddAsync(gymId, Arg.Any<string>());
    }

    [Fact]
    public async Task AnAddThatWorked_IsNotCalledFailed_WhenThePageCannotBeReadAgain_AndASecondTapAddsNothing()
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus");
        var real = GymKit.ServiceAs(h, owner);
        var fails = false;
        var gyms = Substitute.For<IGymService>();
        gyms.GetAsync(gymId).Returns(_ => fails ? throw new TimeoutException() : real.GetAsync(gymId));
        await GymPageKit.RenderAsync<GymManageSections>(h, owner, "gyms", new() { ["GymId"] = gymId }, gyms: gyms, whileOpen: async open =>
        {
            var add = open.The<SectionAdd>();
            (add.Name, fails) = ("Slab", true);
            await add.AddAsync();
            await add.AddAsync();
            Assert.Null(add.Error);
            Assert.Contains("Slab is added.", open.HtmlNow(), StringComparison.Ordinal);
            Assert.Contains("could not be read again", open.HtmlNow(), StringComparison.Ordinal);

            // Typed once more, the name is taken.
            (add.Name, fails) = ("Slab", false);
            await add.AddAsync();
            Assert.NotNull(add.Error);
        });

        Assert.Equal("Slab", Assert.Single(await SectionKit.SectionsAs(h, owner).ListAsync(gymId)).Name);
    }

    private static Task<GymPageKit> PageAsync(WallTestHarness h, User who, Guid gymId, Func<GymPageKit, Task>? whileOpen = null) =>
        GymPageKit.RenderAsync<GymManageSections>(h, who, $"gyms/{gymId}/manage-sections", new() { ["GymId"] = gymId }, whileOpen: whileOpen);
}
