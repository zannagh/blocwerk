// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallUndo;

/// <summary>Who may not undo, and when nothing is undone.</summary>
public class WallUndoRefusalTests
{
    [Theory]
    [InlineData(WallRole.Guest)]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Moderator)]
    public async Task OnlyWallAdmins(WallRole role)
    {
        using var s = await UndoScenario.UpdatedAsync();
        var preview = await s.PreviewAsync();
        var user = new User { Identifier = "other@test", DisplayName = "Other" };
        await s.EditAsync(db =>
        {
            db.Users.Add(user);
            db.WallMembers.Add(new WallMember { WallId = s.WallId, UserId = user.Id, Role = role });
            return Task.CompletedTask;
        });
        s.H.ActingUser = user;

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Service().PreviewAsync(s.WallId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Service().UndoAsync(s.WallId, preview.RecordId, preview.Version));
        await AssertNotUndoneAsync(s);
    }

    [Fact]
    public async Task NotAMember_IsRefused()
    {
        using var s = await UndoScenario.UpdatedAsync();
        s.H.ActingUser = new User { Identifier = "stranger@test", DisplayName = "Stranger" };
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Service().PreviewAsync(s.WallId));
    }

    [Fact]
    public async Task AKioskTablet_IsRefused_EvenForAnAdmin()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(s.WallId);
        await Assert.ThrowsAnyAsync<Exception>(() => s.Service(kiosk: kiosk).PreviewAsync(s.WallId));
        await AssertNotUndoneAsync(s);
    }

    [Fact]
    public async Task ASecondUpdateAlreadyStarted_Refuses()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var preview = await s.PreviewAsync();
        await s.EditAsync(db =>
        {
            WallUpdateSessions.Open(db, s.WallId, 4, s.H.Owner.Id);
            return Task.CompletedTask;
        });

        var ex = await Assert.ThrowsAsync<UserFacingException>(() => s.Service().UndoAsync(s.WallId, preview.RecordId, preview.Version));
        Assert.Equal(WallUndoGuard.OtherUpdateMessage, ex.Message);
        await AssertNotUndoneAsync(s);
    }

    [Fact]
    public async Task ARunningUpdateRun_Refuses()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.EditAsync(db =>
        {
            db.WallRefreshes.Add(new WallRefresh { WallId = s.WallId, CreatedByUserId = s.H.Owner.Id, Status = WallRefreshStatus.Running });
            return Task.CompletedTask;
        });
        await Assert.ThrowsAsync<UserFacingException>(() => s.Service().PreviewAsync(s.WallId));
    }

    [Fact]
    public async Task ARunningCapture_Refuses()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.EditAsync(db =>
        {
            db.WallCaptures.Add(new WallCapture { WallId = s.WallId, CreatedByUserId = s.H.Owner.Id, Status = WallCaptureStatus.Solving });
            return Task.CompletedTask;
        });
        var ex = await Assert.ThrowsAsync<UserFacingException>(() => s.Service().PreviewAsync(s.WallId));
        Assert.Equal(WallUndoGuard.CaptureMessage, ex.Message);
    }

    [Fact]
    public async Task TwoAtOnce_OneWins()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var preview = await s.PreviewAsync();
        var runs = Enumerable.Range(0, 2)
            .Select(_ => Task.Run(() => Record.ExceptionAsync(() => s.Service().UndoAsync(s.WallId, preview.RecordId, preview.Version))))
            .ToList();
        var results = await Task.WhenAll(runs);

        Assert.Single(results, r => r is null);
        Assert.IsType<UserFacingException>(results.Single(r => r is not null));
        await using var db = s.H.CreateContext();
        Assert.Equal(4, (await db.Walls.SingleAsync(w => w.Id == s.WallId)).CurrentGeneration);
        Assert.Equal(1, await db.WallPanels.CountAsync(p => p.Generation == 4));
    }

    [Fact]
    public async Task TheRecordLetsOnlyOneServerWin()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await using var first = s.H.CreateContext();
        await using var second = s.H.CreateContext();
        (await first.WallUpdateRecords.SingleAsync()).UndoneAt = DateTimeOffset.UtcNow;
        (await second.WallUpdateRecords.SingleAsync()).UndoneAt = DateTimeOffset.UtcNow.AddSeconds(1);
        await first.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    [Fact]
    public async Task TheWallChangedSinceThePreview_Refuses()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var preview = await s.PreviewAsync();
        await s.AddBoulderAsync("Late", s.NewHoldId);

        var ex = await Assert.ThrowsAsync<UserFacingException>(() => s.Service().UndoAsync(s.WallId, preview.RecordId, preview.Version));
        Assert.Equal(WallUndoGuard.ChangedMessage, ex.Message);
        await AssertNotUndoneAsync(s);
    }

    [Fact]
    public async Task TooLate_IsNotOffered()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.EditAsync(async db => (await db.WallUpdateRecords.SingleAsync()).AppliedAt = DateTimeOffset.UtcNow.AddDays(-15));
        Assert.Null(await s.Service().PreviewAsync(s.WallId));
    }

    [Fact]
    public async Task AnUpdateWithoutAFullRecord_IsNotOffered()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.EditAsync(async db => (await db.WallUpdateRecords.SingleAsync()).AfterJson = null);
        Assert.Null(await s.Service().PreviewAsync(s.WallId));
    }

    [Fact]
    public async Task AnUpdateThatAddedAPanel_Refuses()
    {
        using var s = await UndoScenario.UpdatedAsync(newCell: true);
        var ex = await Assert.ThrowsAsync<UserFacingException>(() => s.Service().PreviewAsync(s.WallId));
        Assert.Equal(WallUndoPlanner.NewPanelMessage, ex.Message);
    }

    private static async Task AssertNotUndoneAsync(UndoScenario s)
    {
        await using var db = s.H.CreateContext();
        Assert.Equal(3, (await db.Walls.SingleAsync(w => w.Id == s.WallId)).CurrentGeneration);
        Assert.Null((await db.WallUpdateRecords.SingleAsync()).UndoneAt);
        Assert.False(await db.WallPanels.AnyAsync(p => p.Generation == 4));
    }
}
