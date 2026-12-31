// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.DeviceWrites;
using Blocwerk.Core.Tests.Automation;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>/api/v1/walls/{w}/panels/{p}/holds</c>: the per-panel hold editor for the companion app. The hold editors (owner,
/// admins, moderators) read the panel's holds and save a batch in the web's order (added, updated, marked changed,
/// deleted); members and guests get 403, other accounts 404, and a batch naming a hold of another panel 400 before
/// anything is written.
/// </summary>
public sealed class DevicePanelHoldsControllerTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(WallRole.Admin)]
    [InlineData(WallRole.Moderator)]
    public async Task TheHoldEditors_ReadAndSaveABatch_AsTheWebEditorDoes(WallRole? role)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        if (role is { } r)
        {
            f.Harness.ActingUser = await f.Harness.AddMemberAsync($"{r}@test", r);
        }

        var api = Controller(f);
        Assert.Equal(new[] { f.Centre.Id, f.Edge.Id }.Order(), Ok(await api.List(f.Harness.WallId, f.PanelId, default)).Select(h => h.Id).Order());

        var clientId = Guid.NewGuid();
        var batch = new DevicePanelHoldBatchRequest
        {
            Added = [new DevicePanelHoldAdd { ClientId = clientId, X = 0.2, Y = 0.2, Radius = 0.02, Color = "blue", Category = HoldCategory.Foot }],
            Updated =
            [
                new DevicePanelHoldUpdate
                {
                    Id = f.Centre.Id, X = 0.55, Y = 0.5, Radius = 0.03, Color = "red", Category = HoldCategory.Hand, StackedOnHoldId = clientId,
                },
            ],
            MarkedChanged = [f.Centre.Id],
            Deleted = [f.Edge.Id],
        };
        var saved = Value<DevicePanelHoldBatchResponse>(await api.Save(f.Harness.WallId, f.PanelId, batch, default), 200);

        var added = saved.SavedIds[clientId];
        Assert.Equal(["Edge Problem"], saved.Retired.Select(b => b.Name));
        Assert.Equal(new[] { added, f.Centre.Id }.Order(), saved.Holds.Select(h => h.Id).Order());
        var centre = saved.Holds.Single(h => h.Id == f.Centre.Id);
        Assert.Equal((0.55, "red", added), (centre.X, centre.Color, centre.StackedOnHoldId));
        var fresh = saved.Holds.Single(h => h.Id == added);
        Assert.Equal(("Foot", "blue"), (fresh.Category, fresh.Color));
    }

    [Theory]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Guest)]
    public async Task AMemberWhoIsNoEditor_Gets403_AndNothingChanges(WallRole role)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        f.Harness.ActingUser = await f.Harness.AddMemberAsync($"{role}@test", role);

        Refused((await Controller(f).List(f.Harness.WallId, f.PanelId, default)).Result, 403, DevicePanelHoldsController.EditorsOnly);
        Refused(await Controller(f).Save(f.Harness.WallId, f.PanelId, new DevicePanelHoldBatchRequest { Deleted = [f.Edge.Id] }, default), 403);
        await using var db = f.Harness.CreateContext();
        Assert.NotNull(await db.Holds.FindAsync(f.Edge.Id));
    }

    [Fact]
    public async Task AnotherAccount_AndAnUnknownWall_Get404()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var unknown = await Controller(f).List(Guid.NewGuid(), f.PanelId, default);
        f.Harness.ActingUser = await OutsiderAsync(f.Harness);

        Assert.IsType<NotFoundResult>(unknown.Result);
        Assert.IsType<NotFoundResult>((await Controller(f).List(f.Harness.WallId, f.PanelId, default)).Result);
        Assert.IsType<NotFoundResult>(await Controller(f).Save(f.Harness.WallId, f.PanelId, new DevicePanelHoldBatchRequest(), default));
    }

    [Fact]
    public async Task ABatchNamingAHoldOfAnotherPanel_Is400_BeforeAnythingIsWritten()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var batch = new DevicePanelHoldBatchRequest
        {
            Added = [new DevicePanelHoldAdd { ClientId = Guid.NewGuid(), X = 0.2, Y = 0.2, Radius = 0.02 }],
            Updated = [new DevicePanelHoldUpdate { Id = Guid.NewGuid(), X = 0.5, Y = 0.5, Radius = 0.03 }],
        };

        Refused(await Controller(f).Save(f.Harness.WallId, f.PanelId, batch, default), 400, DevicePanelHoldsController.UnknownHold);
        Refused(await Controller(f).Save(f.Harness.WallId, f.PanelId, null, default), 400);
        Assert.Equal(2, Ok(await Controller(f).List(f.Harness.WallId, f.PanelId, default)).Count);
    }

    [Fact]
    public async Task ASavedBatch_IsOneRecordedJournalBatch_WithItsHoldRows()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var batch = new DevicePanelHoldBatchRequest
        {
            Added = [new DevicePanelHoldAdd { ClientId = Guid.NewGuid(), X = 0.2, Y = 0.2, Radius = 0.02 }],
            Deleted = [f.Edge.Id],
        };

        Value<DevicePanelHoldBatchResponse>(await Controller(f).Save(f.Harness.WallId, f.PanelId, batch, default), 200);

        var journalled = Assert.Single(await AutomationApiFixture.ApiBatchesAsync(f.Harness));
        Assert.StartsWith($"{ApiWriteAudit.LabelPrefix}{DevicePanelHoldsController.BatchAction} key:", journalled.Label);
        Assert.Equal(ChangeJournalStatus.Recorded, journalled.Status);
        await using var db = f.Harness.CreateContext();
        Assert.Contains(await db.ChangeJournalEntries.Where(e => e.BatchId == journalled.Id).Select(e => e.EntityType).ToListAsync(), t => t == "Hold");
    }

    /// <summary>
    /// A step fails half-way (the second addition, the first update, the first deletion): the answer has the refusal's
    /// status and what was saved before it, the journal keeps that part as a Failed batch, and a retry of only the rest
    /// completes the panel without adding a hold twice.
    /// </summary>
    [Theory]
    [InlineData("add", 500)]
    [InlineData("update", 403)]
    [InlineData("delete", 400)]
    public async Task AFailedStep_AnswersWhatWasSaved_KeepsAFailedJournalBatch_AndARetryAddsNothingTwice(string step, int status)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var batch = new DevicePanelHoldBatchRequest
        {
            Added = [new DevicePanelHoldAdd { ClientId = first, X = 0.2, Y = 0.2, Radius = 0.02 }, new DevicePanelHoldAdd { ClientId = second, X = 0.3, Y = 0.7, Radius = 0.02 }],
            Updated = [new DevicePanelHoldUpdate { Id = f.Centre.Id, X = 0.55, Y = 0.5, Radius = 0.03, Color = "red" }],
            Deleted = [f.Edge.Id],
        };
        var api = step switch
        {
            "add" => Controller(f, panels: p => FailingCallProxy<IWallPanelService>.Wrap(p, nameof(IWallPanelService.AddPanelHoldAsync), 2, new InvalidOperationException("db gone"))),
            "update" => Controller(f, walls: w => FailingCallProxy<IWallService>.Wrap(w, nameof(IWallService.UpdateHoldAsync), 1, new UnauthorizedAccessException())),
            _ => Controller(f, walls: w => FailingCallProxy<IWallService>.Wrap(w, nameof(IWallService.DeleteHoldRetiringAsync), 1, new UserFacingException("Not now."))),
        };

        var failed = Value<DevicePanelHoldBatchFailed>(await api.Save(f.Harness.WallId, f.PanelId, batch, default), status);

        var (added, updated) = step switch
        {
            "add" => (new[] { first }, Array.Empty<Guid>()),
            "update" => (new[] { first, second }, Array.Empty<Guid>()),
            _ => (new[] { first, second }, new[] { f.Centre.Id }),
        };
        Assert.Equal(added.Order(), failed.Saved.SavedIds.Keys.Order());
        Assert.Equal(updated, failed.Saved.Updated);
        Assert.Empty(failed.Saved.Deleted);
        Assert.Equal(step == "add" ? UserFacingException.GenericMessage : step == "delete" ? "Not now." : DeviceWallRefusal.AdminsOnly, failed.Message);
        var journalled = Assert.Single(await AutomationApiFixture.ApiBatchesAsync(f.Harness));
        Assert.Equal(ChangeJournalStatus.Failed, journalled.Status);

        var retry = new DevicePanelHoldBatchRequest
        {
            Added = [.. batch.Added!.Where(a => !failed.Saved.SavedIds.ContainsKey(a.ClientId))],
            Updated = [.. batch.Updated!.Where(u => !failed.Saved.Updated.Contains(u.Id))],
            Deleted = [.. batch.Deleted!.Where(d => !failed.Saved.Deleted.Contains(d))],
        };
        var done = Value<DevicePanelHoldBatchResponse>(await Controller(f).Save(f.Harness.WallId, f.PanelId, retry, default), 200);
        Assert.Equal(3, done.Holds.Count); // the centre hold and the two added ones, each once; the edge hold is gone
        Assert.Equal(0.55, done.Holds.Single(h => h.Id == f.Centre.Id).X);
    }

    [Fact]
    public async Task TheSameBatchSentTwice_AddsEachHoldOnce_AndCountsTheDeletedOnesAsDone()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var batch = FullBatch(f, Guid.NewGuid(), Guid.NewGuid());

        var first = Value<DevicePanelHoldBatchResponse>(await Controller(f).Save(f.Harness.WallId, f.PanelId, batch, default), 200);
        var again = Value<DevicePanelHoldBatchResponse>(await Controller(f).Save(f.Harness.WallId, f.PanelId, batch, default), 200);

        Assert.Equal(first.SavedIds.OrderBy(p => p.Key), again.SavedIds.OrderBy(p => p.Key));
        Assert.Equal(3, again.Holds.Count); // the centre hold and the two added ones, each once; the edge hold stays gone
        Assert.Empty(again.Retired);
    }

    /// <summary>
    /// The first send stops half-way and its answer never reaches the app (a timeout, a dropped connection): the app sends
    /// the very same batch again, and it completes with every hold once.
    /// </summary>
    [Theory]
    [InlineData("add")]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task TheSameBatchResentAfterAPartialSaveWhoseAnswerWasLost_CompletesWithEveryHoldOnce(string step)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        var batch = FullBatch(f, first, second);
        var failing = step switch
        {
            "add" => Controller(f, panels: p => FailingCallProxy<IWallPanelService>.Wrap(p, nameof(IWallPanelService.AddPanelHoldAsync), 2, new InvalidOperationException("db gone"))),
            "update" => Controller(f, walls: w => FailingCallProxy<IWallService>.Wrap(w, nameof(IWallService.UpdateHoldAsync), 1, new InvalidOperationException("db gone"))),
            _ => Controller(f, walls: w => FailingCallProxy<IWallService>.Wrap(w, nameof(IWallService.DeleteHoldRetiringAsync), 1, new InvalidOperationException("db gone"))),
        };
        var lost = Value<DevicePanelHoldBatchFailed>(await failing.Save(f.Harness.WallId, f.PanelId, batch, default), 500);

        var done = Value<DevicePanelHoldBatchResponse>(await Controller(f).Save(f.Harness.WallId, f.PanelId, batch, default), 200);

        Assert.All(lost.Saved.SavedIds, saved => Assert.Equal(saved.Value, done.SavedIds[saved.Key]));
        Assert.Equal(new[] { f.Centre.Id, done.SavedIds[first], done.SavedIds[second] }.Order(), done.Holds.Select(h => h.Id).Order());
        Assert.Equal(0.55, done.Holds.Single(h => h.Id == f.Centre.Id).X);
    }

    [Fact]
    public async Task ADeletedIdNoHoldHasAnyMore_IsDone()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();

        var done = Value<DevicePanelHoldBatchResponse>(
            await Controller(f).Save(f.Harness.WallId, f.PanelId, new DevicePanelHoldBatchRequest { Deleted = [Guid.NewGuid(), f.Edge.Id] }, default), 200);

        Assert.Equal([f.Centre.Id], done.Holds.Select(h => h.Id));
    }

    [Theory]
    [InlineData("panel")]
    [InlineData("wall")]
    public async Task ADeletedIdOfAnotherPanelsOrWallsHold_Is400_AndNothingIsDeleted(string whose)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        Guid elsewhere;
        await using (var db = f.Harness.CreateContext())
        {
            if (whose == "panel")
            {
                elsewhere = await db.Holds.Where(h => h.WallPanelId != f.PanelId).Select(h => h.Id).FirstAsync();
            }
            else
            {
                var other = new Wall { Name = "Other", OwnerId = f.Harness.Owner.Id };
                var hold = new Hold { WallId = other.Id, X = 0.5, Y = 0.5, Radius = 0.02 };
                db.Walls.Add(other);
                db.Holds.Add(hold);
                await db.SaveChangesAsync();
                elsewhere = hold.Id;
            }
        }

        var batch = new DevicePanelHoldBatchRequest { Deleted = [f.Edge.Id, elsewhere] };
        Refused(await Controller(f).Save(f.Harness.WallId, f.PanelId, batch, default), 400, DevicePanelHoldsController.NotThisPanels);

        await using var check = f.Harness.CreateContext();
        Assert.Equal(2, await check.Holds.IgnoreQueryFilters().CountAsync(h => h.Id == elsewhere || h.Id == f.Edge.Id));
    }

    /// <summary>
    /// Writing a saved hold's receipt fails twice and then works: the save goes on, and a resend gets the saved hold back
    /// (the receipt was written on the third try) instead of adding it again.
    /// </summary>
    [Fact]
    public async Task AReceiptThatFailsTwice_IsWrittenOnTheThirdTry_AndAResendAddsNothing()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var clientId = Guid.NewGuid();
        var batch = new DevicePanelHoldBatchRequest { Added = [new DevicePanelHoldAdd { ClientId = clientId, X = 0.2, Y = 0.2, Radius = 0.02 }] };

        // Context 1 takes the receipt, 2 and 3 (the first two completions) fail, 4 completes it.
        var flaky = new FailingContextFactory(f.Harness.DbContextFactory, 2, 3);
        var saved = Value<DevicePanelHoldBatchResponse>(await Controller(f, receiptContexts: flaky).Save(f.Harness.WallId, f.PanelId, batch, default), 200);
        var again = Value<DevicePanelHoldBatchResponse>(await Controller(f).Save(f.Harness.WallId, f.PanelId, batch, default), 200);

        Assert.Equal(saved.SavedIds[clientId], again.SavedIds[clientId]);
        Assert.Equal(3, again.Holds.Count);
    }

    /// <summary>
    /// Writing the receipt fails every time: the hold is saved and its id answered, and a resend is told to wait (409)
    /// rather than adding the hold a second time.
    /// </summary>
    [Fact]
    public async Task AReceiptThatNeverGetsWritten_StillAnswersTheSavedHold_AndAResendWaits()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var clientId = Guid.NewGuid();
        var batch = new DevicePanelHoldBatchRequest { Added = [new DevicePanelHoldAdd { ClientId = clientId, X = 0.2, Y = 0.2, Radius = 0.02 }] };

        var broken = new FailingContextFactory(f.Harness.DbContextFactory, 2, 3, 4);
        var saved = Value<DevicePanelHoldBatchResponse>(await Controller(f, receiptContexts: broken).Save(f.Harness.WallId, f.PanelId, batch, default), 200);
        var again = Value<DevicePanelHoldBatchFailed>(await Controller(f).Save(f.Harness.WallId, f.PanelId, batch, default), 409);

        Assert.Contains(saved.SavedIds[clientId], saved.Holds.Select(h => h.Id));
        Assert.Equal(DevicePanelHoldsController.StillSaving, again.Message);
        Assert.Equal(3, Ok(await Controller(f).List(f.Harness.WallId, f.PanelId, default)).Count);
    }

    [Fact]
    public async Task AnAddedHoldStillBeingSavedByAnEarlierSend_Is409_AndNotAddedTwice()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var clientId = Guid.NewGuid();
        await new DeviceWriteReceiptService(f.Harness.DbContextFactory)
            .ClaimAsync(f.Harness.Owner.Id, clientId, DevicePanelHoldsController.ReceiptKind, f.PanelId, default);
        var batch = new DevicePanelHoldBatchRequest { Added = [new DevicePanelHoldAdd { ClientId = clientId, X = 0.2, Y = 0.2, Radius = 0.02 }] };

        var stopped = Value<DevicePanelHoldBatchFailed>(await Controller(f).Save(f.Harness.WallId, f.PanelId, batch, default), 409);

        Assert.Equal(DevicePanelHoldsController.StillSaving, stopped.Message);
        Assert.Empty(stopped.Saved.SavedIds);
        Assert.Equal(2, Ok(await Controller(f).List(f.Harness.WallId, f.PanelId, default)).Count);
    }

    [Fact]
    public async Task AClientIdUsedForAnotherWrite_Is400_AndAnEmptyOne_Is400BeforeAnything()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var clientId = Guid.NewGuid();
        await new DeviceWriteReceiptService(f.Harness.DbContextFactory).ClaimAsync(f.Harness.Owner.Id, clientId, "gallery", f.Harness.WallId, default);

        var taken = new DevicePanelHoldBatchRequest { Added = [new DevicePanelHoldAdd { ClientId = clientId, X = 0.2, Y = 0.2, Radius = 0.02 }] };
        Assert.Equal(DevicePanelHoldsController.ClientIdTaken, Value<DevicePanelHoldBatchFailed>(await Controller(f).Save(f.Harness.WallId, f.PanelId, taken, default), 400).Message);
        var empty = new DevicePanelHoldBatchRequest { Added = [new DevicePanelHoldAdd { X = 0.2, Y = 0.2, Radius = 0.02 }] };
        Refused(await Controller(f).Save(f.Harness.WallId, f.PanelId, empty, default), 400, DevicePanelHoldsController.MissingClientId);
        Assert.Equal(2, Ok(await Controller(f).List(f.Harness.WallId, f.PanelId, default)).Count);
    }

    private static DevicePanelHoldBatchRequest FullBatch(PanelCropFixture f, Guid first, Guid second) => new()
    {
        Added = [new DevicePanelHoldAdd { ClientId = first, X = 0.2, Y = 0.2, Radius = 0.02 }, new DevicePanelHoldAdd { ClientId = second, X = 0.3, Y = 0.7, Radius = 0.02 }],
        Updated = [new DevicePanelHoldUpdate { Id = f.Centre.Id, X = 0.55, Y = 0.5, Radius = 0.03, Color = "red" }],
        Deleted = [f.Edge.Id],
    };

    [Theory]
    [InlineData("deleted")]
    [InlineData("markedChanged")]
    [InlineData("updated")]
    [InlineData("added")]
    public async Task ARepeatedId_Is400_BeforeAnythingIsWritten(string list)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var clientId = Guid.NewGuid();
        var batch = list switch
        {
            "deleted" => new DevicePanelHoldBatchRequest { Deleted = [f.Edge.Id, f.Edge.Id] },
            "markedChanged" => new DevicePanelHoldBatchRequest { MarkedChanged = [f.Centre.Id, f.Centre.Id] },
            "updated" => new DevicePanelHoldBatchRequest
            {
                Updated = [new DevicePanelHoldUpdate { Id = f.Centre.Id, X = 0.5, Y = 0.5, Radius = 0.03 }, new DevicePanelHoldUpdate { Id = f.Centre.Id, X = 0.6, Y = 0.5, Radius = 0.03 }],
            },
            _ => new DevicePanelHoldBatchRequest
            {
                Added = [new DevicePanelHoldAdd { ClientId = clientId, X = 0.2, Y = 0.2, Radius = 0.02 }, new DevicePanelHoldAdd { ClientId = clientId, X = 0.3, Y = 0.3, Radius = 0.02 }],
            },
        };

        Refused(await Controller(f).Save(f.Harness.WallId, f.PanelId, batch, default), 400);
        Assert.Equal(2, Ok(await Controller(f).List(f.Harness.WallId, f.PanelId, default)).Count);
        Assert.Empty(await AutomationApiFixture.ApiBatchesAsync(f.Harness));
    }

    internal static T Value<T>(IActionResult result, int status)
    {
        var answer = Assert.IsAssignableFrom<ObjectResult>(result);
        Assert.Equal(status, answer.StatusCode ?? 200);
        return Assert.IsType<T>(answer.Value);
    }

    internal static T Ok<T>(ActionResult<T> result) => Assert.IsAssignableFrom<T>(Assert.IsType<OkObjectResult>(result.Result).Value);

    private static void Refused(IActionResult? result, int status, string? message = null)
    {
        var refused = Assert.IsAssignableFrom<ObjectResult>(result);
        Assert.Equal(status, refused.StatusCode);
        var error = Assert.IsType<ApiErrorResponse>(refused.Value);
        if (message is not null)
        {
            Assert.Equal(message, error.Message);
        }
    }

    private static async Task<User> OutsiderAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var user = new User { Identifier = "outsider@test", DisplayName = "Outsider" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    internal static DevicePanelHoldsController Controller(
        PanelCropFixture f,
        Func<IWallService, IWallService>? walls = null,
        Func<IWallPanelService, IWallPanelService>? panels = null,
        IDbContextFactory<BlocwerkDbContext>? receiptContexts = null)
    {
        var h = f.Harness;
        var journal = AutomationApiFixture.Journal(h);
        var journalled = new JournallingDbContextFactory(h.DbContextFactory.ConnectionString, journal);
        IWallPanelService panelService = new WallPanelService(
            journalled, h.CurrentUser, h.HoldDetection, Substitute.For<IHoldOverlapMatcher>(), NullLogger<WallPanelService>.Instance);
        IWallService wallService = new WallService(journalled, h.CurrentUser, h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance);
        return new DevicePanelHoldsController(
            panels?.Invoke(panelService) ?? panelService,
            walls?.Invoke(wallService) ?? wallService,
            h.DbContextFactory,
            h.CurrentUser,
            AutomationApiFixture.Audit(h, journal),
            new DeviceWriteReceiptService(receiptContexts ?? h.DbContextFactory),
            NullLogger<DevicePanelHoldsController>.Instance,
            new Blocwerk.Core.Services.HoldProducts.WallHoldProductService(
                h.DbContextFactory, h.CurrentUser, Substitute.For<Blocwerk.Core.Abstractions.IKioskContext>(),
                NullLogger<Blocwerk.Core.Services.HoldProducts.WallHoldProductService>.Instance))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };
    }
}
