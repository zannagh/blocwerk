// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture.ScanImport;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.ScanCarry;

/// <summary>
/// A one-panel wall at generation 2 with 12 placed holds 1000 mm apart, each on its own boulder, and a scan that sees
/// them all. The picture is 4000 x 4000 mm of facet "0". Hold 5 looks four times its old size, hold 11 is gone.
/// </summary>
internal sealed class ScanUpdateWall
{
    private ScanUpdateWall(WallTestHarness h, IHoldOverlapMatcher matcher, IHoldPresenceProbe? probe)
    {
        Harness = h;
        Service = new WallBigUpdateService(
            h.DbContextFactory, h.CurrentUser, h.HoldDetection, matcher, NullLogger<WallBigUpdateService>.Instance, presenceProbe: probe);
        Photo = probe is null ? [1, 2, 3] : CaptureScenario.TinyJpeg(5);
        Sessions = WallUpdateSessionFixture.Sessions(h);
    }

    public WallTestHarness Harness { get; }

    public WallBigUpdateService Service { get; }

    public WallUpdateSessionService Sessions { get; }

    /// <summary>Every photo of the wall, old and new: real (tiny) pictures when the look check runs, else placeholder bytes.</summary>
    public byte[] Photo { get; }

    public Guid WallId { get; private set; }

    public Guid ModelId { get; private set; }

    public List<Guid> Old { get; } = [];

    public List<Guid> Boulders { get; } = [];

    public static double X(int i) => 0.1 + ((i % 4) * 0.25);

    public static double Y(int i) => 0.1 + ((i / 4) * 0.3) + ((i % 2) * 0.02);

    /// <summary>Seeds the wall; with <paramref name="probe"/> the look check runs on real (tiny) photos.</summary>
    public static async Task<ScanUpdateWall> SeedAsync(
        WallTestHarness h, IHoldOverlapMatcher? matcher = null, WallUpdateMode mode = WallUpdateMode.Scan, IHoldPresenceProbe? probe = null)
    {
        var w = new ScanUpdateWall(h, matcher ?? new PositionHoldMatcher(), probe);
        await using var db = h.CreateContext();
        db.Users.Add(h.Owner);
        var wall = new Wall
        {
            Name = "Attic", OwnerId = h.Owner.Id, CurrentGeneration = 2, Photo = w.Photo, PhotoContentType = "image/jpeg",
            UsesMultipleImages = true, UpdateMode = mode,
        };
        var panel = new WallPanel { WallId = wall.Id, Photo = w.Photo, PhotoContentType = "image/jpeg", Generation = 2 };
        var model = new WallGeometryModel { WallId = wall.Id, Json = "{}", SchemaVersion = 1, Source = "test", IsActive = true };
        db.AddRange(wall, panel, model, new WallMember { WallId = wall.Id, UserId = h.Owner.Id, Role = WallRole.Admin });
        (w.WallId, w.ModelId) = (wall.Id, model.Id);
        for (var i = 0; i < 12; i++)
        {
            w.AddHold(db, wall.Id, panel.Id, i);
        }

        await db.SaveChangesAsync();
        w.Detections(Enumerable.Range(0, 11).Select(i => (X(i) + (0 * i), Y(i))));
        return w;
    }

    public void Detections(IEnumerable<(double X, double Y)> spots) => Detections(spots.Select(s => (s.X, s.Y, 0.0075)));

    /// <summary>What the detector finds on the new photo, each with its own radius.</summary>
    public void Detections(IEnumerable<(double X, double Y, double Radius)> spots)
    {
        var found = spots.Select(s => new DetectedHold(s.X, s.Y, s.Radius, null, 0.9)).ToList();
        Harness.HoldDetection.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>()).Returns(_ => Task.FromResult(found.ToList()));
    }

    public Task<BigUpdateSession> StageAsync() =>
        Service.StageScanAsync(WallId, [new BigUpdatePhoto(Photo, "image/jpeg", 0, 0, Locate)], ModelId);

    /// <summary>Records the defaults and the cards, as the update run does.</summary>
    public async Task RecordAsync(BigUpdateSession session)
    {
        var quick = QuickUpdateDefaults.Build(session, await StagedAsync());
        var cards = UpdateExceptionBuilder.Build(session, quick);
        await Sessions.SaveDefaultDecisionsAsync(WallId, new DefaultDecisions(
            quick.Carryover, quick.AcceptedNewCentreHoldIds, quick.RemovedNewCentreHoldIds, quick.Neighbours, WallUpdatePhase.Carryover, cards));
    }

    /// <summary>Applies what is recorded, as the confirm screen does.</summary>
    public async Task ApplyAsync()
    {
        var session = await Service.ResumeAsync(WallId);
        var actors = new WallRefreshActors(null!, null!, Service, Sessions, null);
        var promotable = await RefreshDecisions.LoadAsync(WallId, actors, session, await StagedAsync());
        await Service.PromoteAsync(WallId, promotable.Scoped with { ExpectedMovesVersion = promotable.Moves.Version });
    }

    public async Task<UpdateExceptionInfo> CardAsync(int i) =>
        (await Sessions.GetUpdateExceptionsAsync(WallId)).Single(c => c.Kind == UpdateExceptionKind.ScanLinkProposal && c.OldHoldId == Old[i]);

    /// <summary>The hold a boulder uses now.</summary>
    public async Task<Guid?> LinkedAsync(int i)
    {
        await using var db = Harness.CreateContext();
        return (await db.BoulderHolds.SingleOrDefaultAsync(b => b.BoulderId == Boulders[i]))?.HoldId;
    }

    private static ScanPlanePoint Locate(double x, double y) => new("0", x * 4000, (1 - y) * 4000);

    private async Task<Dictionary<Guid, IReadOnlyList<Guid>>> StagedAsync()
    {
        await using var db = Harness.CreateContext();
        var holds = await db.Holds.Where(x => x.WallId == WallId && x.Generation == 3).ToListAsync();
        return holds.GroupBy(x => x.WallPanelId!.Value).ToDictionary(g => g.Key, g => (IReadOnlyList<Guid>)g.Select(x => x.Id).ToList());
    }

    private void AddHold(Data.BlocwerkDbContext db, Guid wallId, Guid panelId, int i)
    {
        var at = Locate(X(i), Y(i));
        var hold = new Hold
        {
            WallId = wallId, WallPanelId = panelId, X = X(i), Y = Y(i), Radius = 0.0075, Generation = 2, Name = $"hold {i}",
            FacetId = at.FacetId, PlaneAMm = at.A, PlaneBMm = at.B, WidthMm = i == 5 ? 240 : 60, HeightMm = i == 5 ? 200 : 50, IsAutoDetected = true,
        };
        var boulder = new Boulder { WallId = wallId, Name = $"boulder {i}", CreatedByUserId = Harness.Owner.Id, Generation = 2 };
        db.AddRange(hold, boulder, new BoulderHold { BoulderId = boulder.Id, HoldId = hold.Id });
        Old.Add(hold.Id);
        Boulders.Add(boulder.Id);
    }
}
