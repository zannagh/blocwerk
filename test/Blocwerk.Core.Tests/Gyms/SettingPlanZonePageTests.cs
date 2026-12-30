// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Gyms.Plan;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Which time zone the plan's page sends with a date.</summary>
public sealed class SettingPlanZonePageTests
{
    [Theory]
    [InlineData(SettingPlanKit.Berlin, null)]
    [InlineData(null, "America/New_York")]
    public async Task TheBrowsersZone_IsSentOnlyForAGymWithoutOne(string? saved, string? sent)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var day = SettingPlanKit.Ahead();
        var section = new SectionPlanView(w.SectionId, "Cave", null, null, new TimeOnly(18, 0), 0, 1);
        var plan = new GymSettingPlan(saved, new TimeOnly(18, 0), true, day.AddDays(-3), [section]);
        var plans = Substitute.For<ISettingPlanService>();
        plans.ReadAsync(w.GymId, Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<GymSettingPlan?>(plan));
        plans.SetAsync(default, default!, default, default, default, default).ReturnsForAnyArgs(Task.FromResult<IReadOnlyList<Guid>>([]));
        plans.ReadClosedAsync(default).ReturnsForAnyArgs(Task.FromResult<IReadOnlyList<SectionPlanView>>([]));
        var js = Substitute.For<IJSRuntime>();
        js.InvokeAsync<string?>("bwTime.zone", Arg.Any<object?[]?>()).Returns(_ => new ValueTask<string?>("America/New_York"));
        var given = new Dictionary<string, object?> { [nameof(GymPlanPage.GymId)] = w.GymId };

        await GymPageKit.RenderAsync<GymPlanPage>(
            h, w.Moderator, $"gyms/{w.GymId}/plan", given, js: js, plans: plans,
            whileOpen: async open =>
            {
                // The test's renderer never calls this by itself.
                var afterRender = typeof(GymPlanPage).GetMethod("OnAfterRenderAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
                await open.TapAsync<GymPlanPage>(page => (Task)afterRender.Invoke(page, [true])!);
                await open.TapAsync<SettingPlanRow>(row => row.OnSet.InvokeAsync((day, null)));
            });

        await plans.Received(1).SetAsync(w.GymId, Arg.Any<IReadOnlyCollection<Guid>>(), day, null, sent, Arg.Any<CancellationToken>());
    }
}
