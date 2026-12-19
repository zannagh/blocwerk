// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

public sealed class PublicGuestReaderTests
{
    [Fact]
    public async Task OnlyStrangersOnAnOpenWallUsePublicReads()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var h = w.Harness;
        var kiosk = Substitute.For<IKioskContext>();
        var reader = Reader(w, h.CurrentUser, kiosk);
        foreach (var user in new[] { h.Owner, w.Sharing, await h.AddMemberAsync("mod@test", WallRole.Moderator), await h.AddMemberAsync("guest@test", WallRole.Guest) })
        {
            h.ActingUser = user;
            Assert.False(await reader.IsGuestAsync(h.WallId, null));
        }

        h.ActingUser = await w.VisitorBlockingAsync(w.Hidden);
        Assert.True(await reader.IsGuestAsync(h.WallId, null));
        Assert.False(await reader.IsGuestAsync(h.WallId, "share"));
        Assert.True(await Reader(w).IsGuestAsync(h.WallId, null));
        Assert.False(await Reader(w).IsGuestAsync(h.WallId, "share"));
        kiosk.IsKiosk.Returns(true);
        Assert.False(await reader.IsGuestAsync(h.WallId, null));
        kiosk.IsKiosk.Returns(false);
        kiosk.VisitorExpiresAt.Returns(DateTimeOffset.UtcNow.AddMinutes(2));
        Assert.False(await reader.IsGuestAsync(h.WallId, null));
        Assert.False(await Reader(w, enabled: false).IsGuestAsync(h.WallId, null));
        Assert.Null(await Reader(w, enabled: false).ReadAsync(h.WallId));
    }

    [Fact]
    public async Task EveryProjectionOmitsSecretsAndHiddenPeople()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var wallId = w.Harness.WallId;
        var draft = await w.BoulderAsync(b => b.IsDraft = true);
        var archived = await w.BoulderAsync(b => b.IsArchived = true);
        var variant = await w.BoulderAsync(b =>
        {
            b.ParentBoulderId = w.BoulderId;
            b.CreatedByUserId = w.Sharing.Id;
        });
        await w.CommentAsync(w.Hidden, "secret-comment");
        await w.CommentAsync(w.Sharing, "shared-comment");
        var hiddenClip = await w.VideoAsync(w.Hidden);
        var clip = await w.VideoAsync(w.Sharing);
        var panel = new WallPanel { WallId = wallId, Photo = [1], Generation = 0, StagedByUserId = w.Hidden.Id };
        var maker = new HoldManufacturer { Name = "Maker", CreatedByUserId = w.Hidden.Id };
        var product = new HoldProduct { Name = "Pinch", ManufacturerId = maker.Id, CreatedByUserId = w.Hidden.Id };
        var hold = new Hold { WallId = wallId, WallPanelId = panel.Id, X = 0.3, Y = 0.4, HoldProductId = product.Id };
        await using (var db = w.Harness.CreateContext())
        {
            var wall = await db.Walls.SingleAsync();
            wall.JoinToken = "secret-invite";
            wall.ShareToken = "secret-share";
            var boulder = await db.Boulders.SingleAsync(b => b.Id == w.BoulderId);
            boulder.CreatedByUserId = w.Hidden.Id;
            boulder.ParentBoulderId = draft;
            db.AddRange(maker, product, panel, hold, new BoulderHold { BoulderId = w.BoulderId, HoldId = hold.Id },
                new WallStyle { WallId = wallId, Name = "Custom style", Flag = (BoulderStyle)(1 << 20) },
                new WallHoldType { WallId = wallId, Name = "Custom grip", Flag = (BoulderHoldType)(1 << 20) },
                new WallGeometryModel { WallId = wallId, Json = Wall3DViewBuilderTests.SolvedJson, Source = "test", IsActive = true, CreatedByUserId = w.Hidden.Id },
                new WallSegment { WallId = wallId, Name = "Slab", MeasuredAngle = -5 });
            await db.SaveChangesAsync();
        }

        var reader = Reader(w);
        var wallPage = Assert.IsType<PublicGuestPage>(await reader.ReadAsync(wallId));
        var page = Assert.IsType<PublicGuestPage>(await reader.ReadAsync(wallId, w.BoulderId, withContent: true));
        Assert.NotEqual(wallPage.Visit, page.Visit);
        Assert.Equal(clip, Assert.Single(page.Videos).Id);
        Assert.Contains(page.Comments, c => c.Text == "shared-comment");
        Assert.Contains(page.Comments, c => c.Text is null && c.Skeleton is not null);
        Assert.Equal(w.Sharing.DisplayName, page.Credits[variant]);
        Assert.Equal(variant, Assert.Single(page.Variants(w.BoulderId)).Id);
        Assert.Equal(hold.Id, Assert.Single(page.OnPanel(panel.Id)).Id);
        Assert.Equal("Pinch", Assert.Single(page.Products).Name);
        Assert.Equal("Custom style", Assert.Single(page.Styles.Own).Name);
        Assert.Equal("Custom grip", Assert.Single(page.HoldTypes.Own).Name);
        Assert.Equal(-5, Assert.Single(page.Angles).MeasuredAngle);
        Assert.Equal(w.BoulderId, page.Model.View?.BoulderId);
        var inventory = await reader.InventoryAsync(wallId);
        Assert.NotNull(inventory);
        Assert.False(inventory.CanEditHolds);
        Assert.Equal(product.Id, Assert.Single(inventory.Holds!.Holds).Product);
        var serialized = JsonSerializer.Serialize(new { wallPage, page, inventory }, new JsonSerializerOptions { ReferenceHandler = ReferenceHandler.IgnoreCycles });
        foreach (var secret in new[] { "secret-invite", "secret-share", "secret-comment", w.Hidden.DisplayName, w.Hidden.Id.ToString(),
            w.Sharing.Id.ToString(), hiddenClip.ToString(), draft.ToString(), archived.ToString(), w.Harness.Owner.Id.ToString() })
        {
            Assert.DoesNotContain(secret, serialized, StringComparison.OrdinalIgnoreCase);
        }

        w.Harness.ActingUser = await w.VisitorBlockingAsync(w.Sharing);
        var blocked = await Reader(w, w.Harness.CurrentUser).ReadAsync(wallId, w.BoulderId, withContent: true);
        Assert.Empty(blocked!.Videos);
        Assert.Null(Assert.Single(blocked.Comments).Text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NextReadClosesOnMaintenanceOrRevocation(bool maintenance)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var reader = Reader(w);
        var id = w.Harness.WallId;
        Assert.NotNull(await reader.ReadAsync(id));
        await using var db = w.Harness.CreateContext();
        await db.Walls.ExecuteUpdateAsync(s => s.SetProperty(x => x.UnderMaintenance, maintenance).SetProperty(x => x.IsPublic, maintenance));
        Assert.False(await reader.StillPublicAsync(id));
        Assert.False(await reader.IsGuestAsync(id, null));
        Assert.Null(await reader.ReadAsync(id, w.BoulderId, withContent: true));
        Assert.Null(await reader.InventoryAsync(id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARealPublicReadGrantsNoWrites(bool signedIn)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var h = w.Harness;
        h.ActingUser = await w.VisitorBlockingAsync(w.Hidden);
        if (!signedIn)
        {
            h.CurrentUser.GetCurrentUserAsync().Returns(_ => Task.FromException<User>(new UnauthorizedAccessException()));
        }

        var reader = Reader(w, h.CurrentUser);
        Assert.True(await reader.IsGuestAsync(h.WallId, null));
        Assert.NotNull(await reader.ReadAsync(h.WallId, w.BoulderId, withContent: true));
        var projects = new BoulderProjectService(h.DbContextFactory, h.CurrentUser, Substitute.For<IKioskContext>(), h.FeedbackService, NullLogger<BoulderProjectService>.Instance);
        var comments = new CommentService(h.DbContextFactory, h.CurrentUser, h.ActivityLog, NullLogger<CommentService>.Instance);
        var id = w.BoulderId;
        Func<Task>[] writes =
        [
            () => h.AttemptService.LogAttemptAsync(id, AttemptType.Send), () => h.SessionService.StartSessionAsync(h.WallId),
            () => h.FeedbackService.SetRatingAsync(id, 4), () => h.FeedbackService.SetFavoriteAsync(id, true),
            () => projects.SetProjectAsync(id, true), () => h.BoulderService.ProposeGradeAsync(id, "7A"),
            () => h.BoulderService.CreateBoulderAsync(h.WallId, "Mine", "6A", [], isDraft: true),
            () => h.WallService.GetOrCreateJoinTokenAsync(h.WallId), () => h.BetaVideoService.EnsureCanUploadAsync(id),
            () => comments.AddCommentAsync(id, "test"), () => h.BoulderService.ArchiveBoulderAsync(id),
            () => h.WallService.AddHoldAsync(h.WallId, 0.5, 0.5, 0.1, null), () => h.BoulderService.DeleteBoulderAsync(id),
            () => h.WallService.DeleteWallAsync(h.WallId),
        ];
        foreach (var write in writes)
        {
            var error = await Record.ExceptionAsync(write);
            Assert.True(error is UnauthorizedAccessException or InvalidOperationException, $"{write.Method.Name}: {error}");
        }

        await using var db = h.CreateContext();
        Assert.Empty(db.Attempts);
        Assert.Empty(db.BoulderComments);
        Assert.False((await db.Boulders.SingleAsync()).IsArchived);
    }

    private static PublicGuestReader Reader(VisitorContentWorld w, ICurrentUserService? user = null, IKioskContext? kiosk = null, bool enabled = true) =>
        new(new PublicOnlyDbContextFactory(w.Harness.RootContextFactory, enabled ? PublicWallsSwitch.On : PublicWallsSwitch.Off),
            w.Harness.RootContextFactory, w.Visits, user ?? VisitorContentWorld.Nobody(), kiosk ?? Substitute.For<IKioskContext>());
}
