// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Legal;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Moderation;

/// <summary>
/// The community rules: their text renders from the one Markdown file, sign-up records the tick, and an older account
/// agrees once through <see cref="TermsService"/>, never from a kiosk tablet.
/// </summary>
public sealed class CommunityRulesTests
{
    [Fact]
    public void TheRules_RenderFromTheMarkdownFile_WithTheContactAddress()
    {
        Assert.Contains(BlocwerkContact.Email, CommunityRules.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("{contact}", CommunityRules.Html, StringComparison.Ordinal);
        Assert.Contains("<h2", CommunityRules.Html, StringComparison.Ordinal);
    }

    /// <summary>One person runs an instance in their free time: no text may promise a time for looking at a report.</summary>
    [Fact]
    public void NoText_PromisesAReviewWithinADay()
    {
        var src = Path.Combine(FindRepoRoot(), "src");
        string[] texts =
        [
            Path.Combine(src, "Blocwerk.Core", "Legal", "CommunityRules.md"),
            Path.Combine(src, "Blocwerk.Core", "Services", "ContentReportMail.cs"),
            Path.Combine(src, "Blocwerk.Web", "Components", "Pages", "Administration", "Reports.razor"),
            Path.Combine(src, "Blocwerk.Web", "Components", "Pages", "Support.razor"),
            Path.Combine(src, "Blocwerk.Web", "Components", "Shared", "ReportDialog.razor"),
        ];

        foreach (var text in texts.Select(File.ReadAllText))
        {
            Assert.DoesNotContain("24 hours", text, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("as soon as possible", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Agreeing_StampsTheAccountOnce_AndKeepsTheFirstDate()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        var terms = new TermsService(h.DbContextFactory, h.CurrentUser);

        await terms.AcceptAsync();
        var first = await AcceptedAtAsync(h, h.Owner.Id);
        await terms.AcceptAsync();

        Assert.NotNull(first);
        Assert.Equal(first, await AcceptedAtAsync(h, h.Owner.Id));
        h.CurrentUser.Received().InvalidateCache();
    }

    [Fact]
    public async Task AKioskTablet_CannotAgreeForTheActingMember()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        await h.WithdrawOwnerTermsAsync();
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(h.WallId);

        await Assert.ThrowsAsync<KioskRestrictedException>(() => new TermsService(h.DbContextFactory, h.CurrentUser, kiosk).AcceptAsync());
        Assert.Null(await AcceptedAtAsync(h, h.Owner.Id));
    }

    [Fact]
    public async Task SignUp_RecordsTheTick_OnlyWhenGiven()
    {
        using var h = new WallTestHarness();
        var logins = new PasswordLoginService(h.DbContextFactory, h.PasswordService);

        var ticked = await logins.CreateLocalUserAsync("ticked", "hunter2hunter2", "ticked@example.com", acceptedTerms: true);
        var unticked = await logins.CreateLocalUserAsync("unticked", "hunter2hunter2", "unticked@example.com");

        Assert.NotNull(await AcceptedAtAsync(h, ticked.User!.Id));
        Assert.Null(await AcceptedAtAsync(h, unticked.User!.Id));
    }

    [Theory]
    [InlineData("/walls", true)]
    [InlineData("walls/1/boulders/2?x=1", true)]
    [InlineData("", true)]
    [InlineData("/terms", false)]
    [InlineData("/support", false)]
    [InlineData("privacy", false)]
    [InlineData("/account/logout", false)]
    [InlineData("/settings/delete-account", false)]
    [InlineData("/termsy", true)]
    public void AnAccountThatHasNotAgreed_SeesTheAgreementInsteadOfThePage(string path, bool blocked)
    {
        var fresh = new Entities.User { Identifier = "apple__x" };
        var agreed = new Entities.User { Identifier = "apple__y", TermsAcceptedAt = DateTimeOffset.UtcNow };

        Assert.Equal(blocked, TermsGate.Blocks(fresh, isKiosk: false, path));
        Assert.False(TermsGate.Blocks(agreed, isKiosk: false, path));
        Assert.False(TermsGate.Blocks(fresh, isKiosk: true, path));
        Assert.False(TermsGate.Blocks(null, isKiosk: false, path));
    }

    private static async Task<DateTimeOffset?> AcceptedAtAsync(WallTestHarness h, Guid userId)
    {
        await using var db = h.CreateContext();
        return await db.Users.IgnoreQueryFilters().Where(u => u.Id == userId).Select(u => u.TermsAcceptedAt).FirstAsync();
    }

    private static string FindRepoRoot([CallerFilePath] string here = "") =>
        new FileInfo(here).Directory!.Parent!.Parent!.Parent!.FullName;
}
