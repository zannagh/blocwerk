// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Corrections;
using Blocwerk.Core.Tests.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.LeftOut;

/// <summary>What follows an added piece: Undo of a wall update, live updates of open pages.</summary>
public class WallLeftOutFollowTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UndoOfAWallUpdate_KeepsTheAddedSurface(bool addedBeforeTheUpdate)
    {
        var modelId = Guid.Empty;
        using var s = await UndoScenario.UpdatedAsync(beforeUpdate: async x =>
        {
            modelId = await SeedScanModelAsync(x.H, x.WallId);
            if (addedBeforeTheUpdate)
            {
                await AddAsync(x.H, x.WallId, modelId);
            }
        });
        if (!addedBeforeTheUpdate)
        {
            await AddAsync(s.H, s.WallId, modelId);
        }

        var preview = await s.UndoAsync();

        Assert.Equal(Core.WallUndo.WallUndoModelKind.Unchanged, preview.Model);
        await using var db = s.H.CreateContext();
        var model = await db.WallGeometryModels.SingleAsync(m => m.WallId == s.WallId && m.IsActive);
        Assert.Equal("correction add", model.Source);
        Assert.Equal(1, await db.WallSegments.CountAsync(x => x.WallId == s.WallId && x.MarkerSegmentIndex == 2));
    }

    [Fact]
    public async Task LiveViews_HearOfIt_AsOfACorrection()
    {
        var drop = await HeardAsync((service, h, _) => service.DropSurfaceAsync(h.WallId, "1"));
        var add = await HeardAsync((service, h, s) => service.AddAsync(h.WallId, "u0", s.ModelId));

        Assert.NotEmpty(drop);
        Assert.Subset(add, drop);
    }

    private static async Task<HashSet<string>> HeardAsync(Func<WallGeometryCorrectionService, WallTestHarness, LeftOutScenario, Task> act)
    {
        using var h = new WallTestHarness();
        var s = await LeftOutScenario.SeedAsync(h);
        await using var db = h.CreateContext();
        var seen = await db.WallChanges.Select(c => (long?)c.Seq).MaxAsync() ?? 0;
        var service = new WallGeometryCorrectionService(
            new FeedDbContextFactory(h, new RecordingFeedSignal()), h.CurrentUser, s.Queue, NullLogger<WallGeometryCorrectionService>.Instance);
        await act(service, h, s);
        var feed = await db.WallChanges.Where(c => c.Seq > seen && c.WallId == h.WallId).Select(c => c.Kind).ToListAsync();
        return [.. feed];
    }

    private static Task<string> AddAsync(WallTestHarness h, Guid wallId, Guid modelId) =>
        GeometryCorrectionFixture.Service(h, new CorrectionFollowUpQueue()).AddAsync(wallId, "u0", modelId);

    private static async Task<Guid> SeedScanModelAsync(WallTestHarness h, Guid wallId)
    {
        await using var db = h.CreateContext();
        var model = new Core.Entities.WallGeometryModel
        {
            WallId = wallId, Json = LeftOutScenario.Model, SchemaVersion = 1, Source = "scan", IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow.AddDays(-30),
        };
        db.WallGeometryModels.Add(model);
        await db.SaveChangesAsync();
        return model.Id;
    }
}
