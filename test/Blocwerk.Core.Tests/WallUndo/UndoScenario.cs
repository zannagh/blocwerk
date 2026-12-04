// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallUndo;

/// <summary>
/// A wall with a centre panel (holds 0 to 2) and a right panel (hold 3), updated on the centre only: hold 0 is found again,
/// hold 1 is copied, hold 2 is removed, and there is one new hold. Boulder "Plain" uses 0 and 1, "Frozen" uses 2, "Span"
/// uses 0 and 3. Holds 0 and 3 are linked.
/// </summary>
internal sealed class UndoScenario : IDisposable
{
    private UndoScenario(PostgresTestDatabase? postgres) => H = new WallTestHarness(postgres);

    public WallTestHarness H { get; }

    public Guid WallId { get; private set; }

    public Guid CentreId { get; private set; }

    public List<Guid> Old { get; } = [];

    public Guid Plain { get; private set; }

    public Guid Frozen { get; private set; }

    public Guid Span { get; private set; }

    public Guid TwinId { get; private set; }

    public Guid NewHoldId { get; private set; }

    public Guid UndonePanelId { get; private set; }

    public static async Task<UndoScenario> UpdatedAsync(
        bool newCell = false, PostgresTestDatabase? postgres = null, Func<UndoScenario, Task>? beforeUpdate = null,
        Func<UndoScenario, IDbContextFactory<Data.BlocwerkDbContext>>? factory = null)
    {
        var s = new UndoScenario(postgres);
        await s.SeedAsync();
        if (beforeUpdate is not null)
        {
            await beforeUpdate(s);
        }

        await s.PromoteAsync(newCell, factory?.Invoke(s) ?? s.H.DbContextFactory);
        return s;
    }

    public WallUndoService Service(
        IKioskContext? kiosk = null, IChangeJournal? journal = null, IDbContextFactory<Data.BlocwerkDbContext>? factory = null) =>
        new(factory ?? H.DbContextFactory, H.CurrentUser, NullLogger<WallUndoService>.Instance, journal, kiosk);

    public async Task<WallUndoPreview> PreviewAsync() =>
        await Service().PreviewAsync(WallId) ?? throw new InvalidOperationException("nothing to undo");

    public async Task<WallUndoPreview> UndoAsync()
    {
        var preview = await PreviewAsync();
        await Service().UndoAsync(WallId, preview.RecordId, preview.Version);
        return preview;
    }

    public async Task EditAsync(Func<Data.BlocwerkDbContext, Task> edit)
    {
        await using var db = H.CreateContext();
        await edit(db);
        await db.SaveChangesAsync();
    }

    /// <summary>The copy of an old hold on the version that came back.</summary>
    public async Task<Guid> CopyOfAsync(int index)
    {
        await using var db = H.CreateContext();
        var old = Old[index];
        return (await db.HoldGenerationLinks.SingleAsync(l => l.OldHoldId == old && l.ToGeneration == 4)).NewHoldId!.Value;
    }

    public async Task<List<Guid>> HoldsOfAsync(Guid boulderId)
    {
        await using var db = H.CreateContext();
        return await db.BoulderHolds.Where(bh => bh.BoulderId == boulderId).Select(bh => bh.HoldId).ToListAsync();
    }

    public async Task<Boulder> BoulderAsync(Guid id)
    {
        await using var db = H.CreateContext();
        return await db.Boulders.AsNoTracking().SingleAsync(b => b.Id == id);
    }

    public async Task<Guid> AddBoulderAsync(string name, params Guid[] holds)
    {
        var boulder = new Boulder { WallId = WallId, Name = name, CreatedByUserId = H.Owner.Id, Generation = 3 };
        await EditAsync(db =>
        {
            db.Boulders.Add(boulder);
            db.BoulderHolds.AddRange(holds.Select(h => new BoulderHold { BoulderId = boulder.Id, HoldId = h }));
            return Task.CompletedTask;
        });
        return boulder.Id;
    }

    public void Dispose() => H.Dispose();

    private async Task SeedAsync()
    {
        await using var db = H.CreateContext();
        db.Users.Add(H.Owner);
        var wall = new Wall { Name = "Attic", OwnerId = H.Owner.Id, CurrentGeneration = 2, Photo = [1, 2, 3], PhotoContentType = "image/jpeg", UsesMultipleImages = true };
        db.Walls.Add(wall);
        db.WallMembers.Add(new WallMember { WallId = wall.Id, UserId = H.Owner.Id, Role = WallRole.Admin });
        var centre = new WallPanel { WallId = wall.Id, Photo = [1, 2, 3], PhotoContentType = "image/jpeg", Generation = 2, CreatedAt = DateTimeOffset.UtcNow.AddDays(-100) };
        var right = new WallPanel { WallId = wall.Id, Col = 1, Photo = [4, 5, 6], PhotoContentType = "image/jpeg", Generation = 2 };
        db.WallPanels.AddRange(centre, right);
        for (var i = 0; i < 4; i++)
        {
            var hold = new Hold { WallId = wall.Id, WallPanelId = i < 3 ? centre.Id : right.Id, X = 0.2 + (0.2 * i), Y = 0.3, Generation = 2, Name = $"Old {i}", FacetId = "f1", PlaneAMm = 5, PlaneBMm = 6 };
            db.Holds.Add(hold);
            Old.Add(hold.Id);
        }

        db.HoldLinks.Add(new HoldLink { WallId = wall.Id, HoldAId = Old[0], HoldBId = Old[3] });
        await db.SaveChangesAsync();
        (WallId, CentreId) = (wall.Id, centre.Id);
        Plain = await AddOldBoulderAsync("Plain", Old[0], Old[1]);
        Frozen = await AddOldBoulderAsync("Frozen", Old[2]);
        Span = await AddOldBoulderAsync("Span", Old[0], Old[3]);
    }

    private async Task<Guid> AddOldBoulderAsync(string name, params Guid[] holds)
    {
        var id = await AddBoulderAsync(name, holds);
        await EditAsync(async db => (await db.Boulders.SingleAsync(b => b.Id == id)).Generation = 2);
        return id;
    }

    private async Task PromoteAsync(bool newCell, IDbContextFactory<Data.BlocwerkDbContext> factory)
    {
        var panel = new WallPanel { WallId = WallId, StagedPhoto = [7, 8, 9], StagedPhotoContentType = "image/jpeg", Generation = 3 };
        var twin = new Hold { WallId = WallId, WallPanelId = panel.Id, X = 0.21, Y = 0.31, Generation = 3, IsAutoDetected = true };
        var fresh = new Hold { WallId = WallId, WallPanelId = panel.Id, X = 0.9, Y = 0.9, Generation = 3, IsAutoDetected = true, Name = "Fresh" };
        await EditAsync(db =>
        {
            db.WallPanels.Add(panel);
            db.Holds.AddRange(twin, fresh);
            if (newCell)
            {
                db.WallPanels.Add(new WallPanel { WallId = WallId, Col = -1, StagedPhoto = [9], StagedPhotoContentType = "image/jpeg", Generation = 3 });
            }

            return Task.CompletedTask;
        });
        (TwinId, NewHoldId, UndonePanelId) = (twin.Id, fresh.Id, panel.Id);
        var update = new WallBigUpdateService(
            factory, H.CurrentUser, H.HoldDetection, Substitute.For<IHoldOverlapMatcher>(), NullLogger<WallBigUpdateService>.Instance);
        await update.PromoteAsync(WallId, new BigUpdateConfirmation(
            [new(Old[0], CarryKind.Carried, TwinId), new(Old[1], CarryKind.Carried, null), new(Old[2], CarryKind.Removed, null)],
            [NewHoldId], [], []));
    }
}
