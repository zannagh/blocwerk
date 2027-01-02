// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture.Corrections;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.LeftOut;

/// <summary>Adding a piece a scan left out to a wall already in use: who may, what changes, and when it is refused.</summary>
public class WallLeftOutTests
{
    [Fact]
    public async Task ThePiece_IsOffered_WithItsNewName()
    {
        using var h = new WallTestHarness();
        var s = await LeftOutScenario.SeedAsync(h);

        var state = (await s.Service(h).GetAsync(h.WallId))!;

        Assert.Equal(s.ModelId, state.ModelId);
        Assert.Equal(["Main surface", "Kickboard"], state.Surfaces.Select(f => f.Name));
        var piece = Assert.Single(state.Pieces);
        Assert.Equal((1, "u0", "Surface 2", "not joined to the wall"), (piece.Number, piece.Facet.Id, piece.NewName, piece.Facet.Reason));
        Assert.Equal((1000, 2000), (piece.Facet.WidthMm, piece.Facet.HeightMm));
        Assert.Equal(LeftOutBlock.None, state.Block);
        Assert.Equal(1, await s.Service(h).CountAsync(h.WallId));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Moderator)]
    public async Task OnlyTheOwnerAndAdmins_SeeOrAdd(WallRole? role)
    {
        using var h = new WallTestHarness();
        var s = await LeftOutScenario.SeedAsync(h);
        var other = new User { Identifier = "other@test", DisplayName = "Other", TermsAcceptedAt = DateTimeOffset.UtcNow };
        await using (var db = h.CreateContext())
        {
            db.Users.Add(other);
            if (role is { } r)
            {
                db.WallMembers.Add(new WallMember { WallId = h.WallId, UserId = other.Id, Role = r });
            }

            await db.SaveChangesAsync();
        }

        h.ActingUser = other;

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Service(h).CountAsync(h.WallId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Service(h).GetAsync(h.WallId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.AddAsync(h));
        Assert.Equal(s.ModelId, (await LeftOutScenario.ActiveAsync(h)).Id);
    }

    [Fact]
    public async Task AKiosk_IsRefused()
    {
        using var h = new WallTestHarness();
        var s = await LeftOutScenario.SeedAsync(h);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        var service = GeometryCorrectionFixture.Service(h, s.Queue, kiosk);

        await Assert.ThrowsAsync<KioskRestrictedException>(() => service.AddAsync(h.WallId, "u0", s.ModelId));
    }

    [Fact]
    public async Task Adding_MakesADerivedVersion_WithItsSegment_AndChangesNothingElse()
    {
        using var h = new WallTestHarness();
        var s = await LeftOutScenario.SeedAsync(h);
        var before = JsonNode.Parse((await LeftOutScenario.ActiveAsync(h)).Json)!;

        var name = await s.AddAsync(h);

        Assert.Equal("Surface 2", name);
        var model = await LeftOutScenario.ActiveAsync(h);
        Assert.Equal((s.ModelId, "correction add", WallGeometryFrameSource.Features), (model.DerivedFromModelId, model.Source, model.FrameSource));
        var after = JsonNode.Parse(model.Json)!;
        Assert.Equal("add", after["quality"]!["correction"]!["kind"]!.GetValue<string>());
        after["quality"]!.AsObject().Remove("correction");
        var added = after["segments"]!.AsArray()[2]!;
        Assert.Equal("u0", added["facets"]![0]!["id"]!.GetValue<string>());
        after["segments"]!.AsArray().RemoveAt(2);
        Assert.Equal(before.ToJsonString(), after.ToJsonString());

        await using var db = h.CreateContext();
        var segments = await db.WallSegments.Where(x => x.WallId == h.WallId).OrderBy(x => x.SortOrder).ToListAsync();
        Assert.Equal(["Main surface", "Kickboard", "Surface 2"], segments.Select(x => x.Name));
        Assert.Equal((2, 0, -60, 2), (segments[2].MarkerSegmentIndex, segments[2].Angle, segments[2].Yaw, segments[2].SortOrder));
        Assert.Equal(-60, segments[2].MeasuredYaw!.Value, 0);
        var hold = await db.Holds.SingleAsync(x => x.Id == s.HoldId);
        Assert.Equal(("0", 400d, 900d, 60d, 45d), (hold.FacetId, hold.PlaneAMm!.Value, hold.PlaneBMm!.Value, hold.WidthMm!.Value, hold.HeightMm!.Value));
        Assert.Empty((await s.Service(h).GetAsync(h.WallId))!.Pieces);
        Assert.Equal(0, await s.Service(h).CountAsync(h.WallId));
    }

    [Fact]
    public async Task ASecondTap_OrASecondAdmin_AddsItOnce()
    {
        using var h = new WallTestHarness();
        var s = await LeftOutScenario.SeedAsync(h);
        await s.AddAsync(h);

        var stale = await Assert.ThrowsAsync<UserFacingException>(() => s.AddAsync(h));
        var fresh = await Assert.ThrowsAsync<UserFacingException>(
            async () => await s.Service(h).AddAsync(h.WallId, "u0", (await LeftOutScenario.ActiveAsync(h)).Id));

        Assert.Equal((LeftOutWords.ModelChanged, LeftOutWords.PieceGone), (stale.Message, fresh.Message));
        Assert.Equal(3, WallGeometryDocument.Parse((await LeftOutScenario.ActiveAsync(h)).Json)!.Segments.Count);
    }

    [Theory]
    [InlineData(WallCaptureStatus.ProcessingQueued, LeftOutBlock.Processing)]
    [InlineData(WallCaptureStatus.Processing, LeftOutBlock.Processing)]
    [InlineData(WallCaptureStatus.Importing, LeftOutBlock.Processing)]
    [InlineData(null, LeftOutBlock.Update)]
    public async Task WhileAScanIsProcessed_OrAnUpdateIsOpen_ItIsRefused_AlsoWhenThatStartedAfterThePageOpened(
        WallCaptureStatus? scan, LeftOutBlock block)
    {
        using var h = new WallTestHarness();
        var s = await LeftOutScenario.SeedAsync(h);
        Assert.Equal(LeftOutBlock.None, (await s.Service(h).GetAsync(h.WallId))!.Block);

        await using (var db = h.CreateContext())
        {
            if (scan is { } status)
            {
                db.WallCaptures.Add(new WallCapture { WallId = h.WallId, CreatedByUserId = h.Owner.Id, Status = status });
            }
            else
            {
                db.WallUpdateSessions.Add(new WallUpdateSession
                {
                    WallId = h.WallId, StagedGeneration = 1, CreatedByUserId = h.Owner.Id, Status = WallUpdateSessionStatus.Open,
                });
            }

            await db.SaveChangesAsync();
        }

        var refusal = await Assert.ThrowsAsync<UserFacingException>(() => s.AddAsync(h));

        Assert.Equal(LeftOutWords.Sentence(block), refusal.Message);
        Assert.Equal(block, (await s.Service(h).GetAsync(h.WallId))!.Block);
        Assert.Equal(s.ModelId, (await LeftOutScenario.ActiveAsync(h)).Id);
        await using var after = h.CreateContext();
        Assert.Equal(2, await after.WallSegments.CountAsync(x => x.WallId == h.WallId));
    }

    [Fact]
    public async Task AModelWithoutSuchPieces_OffersNothing()
    {
        using var h = new WallTestHarness();
        var s = await LeftOutScenario.SeedAsync(h, Tests.Scan.Processing.ScanCreatedModelSample.Clear());

        Assert.Equal(0, await s.Service(h).CountAsync(h.WallId));
        Assert.Empty((await s.Service(h).GetAsync(h.WallId))!.Pieces);
    }
}
