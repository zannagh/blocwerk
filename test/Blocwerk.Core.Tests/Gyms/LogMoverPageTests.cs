// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.Activities;
using Blocwerk.Web.Components.Pages.Gyms;
using Blocwerk.Web.Components.Shared;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>"Change" on one of the reader's climbs in a gym: pick a day and time, see what moved, take it back.</summary>
public sealed class LogMoverPageTests
{
    [Fact]
    public async Task AClimbMovedToAPickedDay_SaysWhereItWent_AndUndoPutsItBack()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h);
        var climb = await GymKit.AscentsAs(h, sam).LogAsync(gymId, "6A", AttemptType.Send);
        var picked = DateTime.UtcNow.Date.AddDays(-3).AddHours(18);

        await GymPageKit.RenderAsync<GymPage>(h, sam, $"gyms/{gymId}", new() { [nameof(GymPage.GymId)] = gymId }, whileOpen: async kit =>
        {
            var (climbs, mover) = (kit.The<GymClimbs>(), kit.The<LogMover>());
            await climbs.ChangeAsync(Assert.Single(climbs.Listed), "6A");
            Assert.Equal("6A climb", mover.Target!.Label);
            Assert.Contains("When was this 6A climb?", kit.HtmlNow(), StringComparison.Ordinal);

            mover.Pick(picked.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture));
            await mover.MoveAsync();

            Assert.StartsWith($"Moved to {picked.ToString("ddd d MMM", CultureInfo.InvariantCulture)} at Blockhaus.", mover.Answer, StringComparison.Ordinal);
            Assert.True(mover.CanUndo);
            Assert.Null(mover.Target);
            Assert.Equal(new DateTimeOffset(picked, TimeSpan.Zero), await LoggedAtAsync(h, climb.Id));

            await mover.UndoAsync();

            Assert.Equal((LogMover.MovedBack, false), (mover.Answer, mover.CanUndo));
            Assert.Equal(climb.LoggedAt, await LoggedAtAsync(h, climb.Id));
        });
    }

    [Fact]
    public async Task ATimeInTheFuture_IsRefusedInTheSheet_AndTheClimbStays()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var (gymId, _) = await GymKit.GymAsync(h);
        var climb = await GymKit.AscentsAs(h, sam).LogAsync(gymId, "6A", AttemptType.Send);

        await GymPageKit.RenderAsync<GymPage>(h, sam, $"gyms/{gymId}", new() { [nameof(GymPage.GymId)] = gymId }, whileOpen: async kit =>
        {
            var (climbs, mover) = (kit.The<GymClimbs>(), kit.The<LogMover>());
            await climbs.ChangeAsync(Assert.Single(climbs.Listed), "6A");
            mover.Pick(DateTime.UtcNow.AddDays(2).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture));

            await mover.MoveAsync();

            Assert.Equal($"The climb was not moved: {LogMoveService.FutureMessage}", mover.Error);
            Assert.NotNull(mover.Target);
            Assert.Null(mover.Answer);
            Assert.Equal(climb.LoggedAt, await LoggedAtAsync(h, climb.Id));
        });
    }

    private static async Task<DateTimeOffset> LoggedAtAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return (await db.GymAscents.AsNoTracking().SingleAsync(a => a.Id == id)).LoggedAt;
    }
}
