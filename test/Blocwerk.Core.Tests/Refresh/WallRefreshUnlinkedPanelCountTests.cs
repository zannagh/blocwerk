// <copyright file="WallRefreshUnlinkedPanelCountTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Refresh;

/// <summary>
/// The new holds the confirm screen names are those Apply creates, also when a side panel shares no hold with the centre
/// panel: then no link and no dropped detection is recorded for it, and its holds were left out of the number.
/// </summary>
public class WallRefreshUnlinkedPanelCountTests
{
    private const int PerPhoto = 3;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HoldsOfAPanelWithoutLinks_AreCounted(bool fullRevision)
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        s.Capture.Client.IsConfigured = false;
        await SeedTwoPanelWallAsync(h, s);

        var view = await PrepareAsync(h, s, fullRevision);

        Assert.Equal(WallRefreshStatus.ReadyToApply, view.Status);
        var summary = view.Summary!;
        Assert.Equal(0, summary.OverlapLinks);
        await s.Service.ApplyAsync(view.Id, summary.DecisionsVersion);
        await s.RunQueuedAsync();

        Assert.Equal(WallRefreshStatus.Done, (await s.CurrentAsync()).Status);
        await using var db = h.CreateContext();
        var carried = await db.HoldGenerationLinks.Where(l => l.WallId == h.WallId && l.NewHoldId != null).Select(l => l.NewHoldId!.Value).ToListAsync();
        var created = await db.Holds.CountAsync(x => x.WallId == h.WallId && x.Generation == 1 && !carried.Contains(x.Id));
        Assert.True(created > PerPhoto, $"both panels bring new holds, not {created}");
        Assert.Equal(created, summary.NewHolds);
        if (fullRevision)
        {
            Assert.Equal(created, summary.FullRevision!.HoldsCreated);
        }
    }

    private static async Task SeedTwoPanelWallAsync(WallTestHarness h, RefreshScenario s)
    {
        await s.SeedWallAsync(holds: 2);
        await using var db = h.CreateContext();
        db.WallPanels.Add(new WallPanel { WallId = h.WallId, Col = 1, Row = 0, Generation = 0, Photo = [1, 2, 3], PhotoContentType = "image/jpeg" });
        await db.SaveChangesAsync();
    }

    private static async Task<WallRefreshView> PrepareAsync(WallTestHarness h, RefreshScenario s, bool fullRevision)
    {
        h.HoldDetection.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>())
            .Returns(_ => Task.FromResult(Enumerable.Range(0, PerPhoto).Select(i => new DetectedHold(0.2 + (0.25 * i), 0.5, 0.02, null, 0.9)).ToList()));
        var id = await s.DropPhotosAsync();
        await s.Service.SortAsync(id);
        await s.RunQueuedAsync();
        var sorted = await s.CurrentAsync();
        var choices = sorted.Picks.Select(p => new PanelChoice(p.Col, p.Row, sorted.Photos[p.Col].PhotoId)).ToList();
        await s.Service.StartAsync(id, choices, fullRevision: fullRevision);
        await s.RunQueuedAsync();
        return await s.CurrentAsync();
    }
}
