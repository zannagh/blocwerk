// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Pages.Administration;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The page to suggest a gym and the app admins' list, over the real services.</summary>
public sealed class GymRequestPagesTests
{
    [Fact]
    public async Task SuggestingAGym_ShowsSimilarOnesFirst_ThenSendsIt_AndListsIt()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (similar, _) = await GymKit.GymAsync(h, "Blockhaus");
        Assert.Contains("href=\"/gyms/suggest\"", (await GymPageKit.RenderAsync<GymList>(h, sam, "gyms")).Html, StringComparison.Ordinal);

        var page = (await GymPageKit.RenderAsync<GymSuggest>(h, sam, "gyms/suggest")).The<GymSuggest>();
        (page.Name, page.Town) = ("Blockhaus", "Freiburg");
        Assert.False(page.Complete);
        page.Reason = "I climb there every week.";
        Assert.True(page.Complete);
        await page.CheckAsync();
        Assert.Equal([similar], page.Similar!.Select(g => g.Id));
        await page.AskAsync();

        Assert.Null(page.Error);
        Assert.Equal(("Blockhaus", "Freiburg", GymRequestStatus.Pending), page.Mine.Select(r => (r.Name, r.Address, r.Status)).Single());
        Assert.Equal(string.Empty, page.Name + page.Reason);
        await page.WithdrawAsync(page.Mine[0].Id);
        Assert.Equal(GymRequestStatus.Withdrawn, page.Mine[0].Status);
    }

    [Fact]
    public async Task TheAdminList_IsForAppAdmins_ApprovesWithEdits_AndShowsARefusal()
    {
        using var h = new WallTestHarness();
        var (sam, admin) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "admin", appAdmin: true));
        foreach (var name in new[] { "Blockhaus", "Kegelhof" })
        {
            await GymKit.RequestsAs(h, sam).AskAsync(new GymRequestDraft(name, "Freiburg", null, GymRelation.Operator, "<b>why</b>"));
        }

        var rule = Assert.IsType<AuthorizeAttribute>(Assert.Single(typeof(GymRequests).GetCustomAttributes(typeof(AuthorizeAttribute), false)));
        Assert.Equal(BlocwerkPolicies.AppAdmin, rule.Policy);
        var kit = await GymPageKit.RenderAsync<GymRequests>(h, admin, "administration/gym-requests");
        Assert.Contains("Asked by sam, who runs it", kit.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>why</b>", kit.Html, StringComparison.Ordinal);
        Assert.Contains("Write a reason to decline.", kit.Html, StringComparison.Ordinal);

        var page = kit.The<GymRequests>();
        var (first, second) = (page.Waiting![0], page.Waiting[1]);
        first.Name = "Blockhaus Freiburg";
        second.Reason = "Half typed";
        await page.ApproveAsync(first);

        Assert.Equal("Half typed", Assert.Single(page.Waiting!).Reason);
        Assert.Single(await GymKit.ServiceAs(h, sam).SearchAsync("Blockhaus Freiburg", null));
        await page.ApproveAsync(first);
        Assert.Equal(GymRequestService.NotWaitingMessage, page.Error);

        // Suspended while the list is open: the next read says so, and what is typed stays.
        await using var db = h.CreateContext();
        await db.Users.Where(u => u.Id == sam.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SuspendedAt, DateTimeOffset.UtcNow));
        await page.ApproveAsync(first);
        Assert.Equal((false, "Half typed"), page.Waiting!.Select(e => (e.Request.CanApprove, e.Reason)).Single());

        // The admin role lost while the list is open: a refusal, and nothing of the requests stays.
        await db.Users.Where(u => u.Id == admin.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, IdentityRole.User));
        await page.DeclineAsync(second);
        Assert.Equal((0, "Only the app's admins can see and answer these requests."), (page.Waiting!.Count, page.Error));
    }
}
