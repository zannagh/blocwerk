// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// What a demo copy takes over: the wall's live panels, holds and links, its published boulders with their variants and
/// setters, and their ticks and ratings under made-up names. Drafts, archived boulders, older holds, comments, notes and
/// hidden accounts' rows stay behind.
/// </summary>
public sealed class DemoWallCopyTests
{
    [Fact]
    public async Task TheLiveWall_IsCopied_WithItsPhotoHashes()
    {
        using var h = new WallTestHarness();
        await DemoSourceScenario.SeedAsync(h);

        var result = await DemoSourceScenario.CopyAsync(h);

        await using var db = h.CreateContext();
        var wall = await db.Walls.SingleAsync(w => w.Id == result.WallId);
        Assert.Equal(("Test Wall · Demo", true, 1), (wall.Name, wall.IsDemo, wall.CurrentGeneration));
        Assert.Equal(result.ShareToken, wall.ShareToken);
        Assert.NotEqual("source-share", wall.ShareToken);
        var panel = await db.WallPanels.SingleAsync(p => p.WallId == result.WallId);
        var sourcePanel = await db.WallPanels.SingleAsync(p => p.WallId == h.WallId);
        Assert.Equal(sourcePanel.PhotoSha256, panel.PhotoSha256);
        Assert.NotNull(panel.PhotoSha256);

        var holds = await db.Holds.Where(x => x.WallId == result.WallId).ToListAsync();
        Assert.Equal(4, holds.Count);
        Assert.Equal(4, result.Holds);
        var onPanel = Assert.Single(holds, x => x.WallPanelId == panel.Id);
        Assert.Equal((0.1, 0.2), (onPanel.PullDx, onPanel.PullDy));
        Assert.Equal((40.0, HoldForHand.Right, true), (onPanel.TurnDeg, onPanel.ForHand, onPanel.UseWallArrow));
        Assert.NotNull(onPanel.TurnFrameId);
        var link = await db.HoldLinks.SingleAsync(l => l.WallId == result.WallId);
        Assert.Equal(onPanel.Id, link.HoldBId);
        Assert.Null(link.CreatedByUserId);
    }

    [Fact]
    public async Task PublishedBoulders_AndTheirVariants_AreCopied_DraftsAndArchivedAreNot()
    {
        using var h = new WallTestHarness();
        var s = await DemoSourceScenario.SeedAsync(h);

        var result = await DemoSourceScenario.CopyAsync(h);

        await using var db = h.CreateContext();
        var boulders = await db.Boulders.Include(b => b.BoulderHolds).Where(b => b.WallId == result.WallId).ToListAsync();
        Assert.Equal(["Crimp line", "Crimp line, sit"], boulders.Select(b => b.Name).Order());
        var main = boulders.Single(b => b.Name == "Crimp line");
        var variant = boulders.Single(b => b.Name == "Crimp line, sit");
        Assert.Equal(main.Id, variant.ParentBoulderId);
        Assert.Equal(2, main.BoulderHolds.Count);
        var demoHolds = await db.Holds.Where(x => x.WallId == result.WallId).Select(x => x.Id).ToListAsync();
        Assert.All(boulders.SelectMany(b => b.BoulderHolds), bh => Assert.Contains(bh.HoldId, demoHolds));
        Assert.DoesNotContain(boulders, b => b.Id == s.Published || b.Id == s.Variant);
    }

    [Fact]
    public async Task TicksAndRatings_ComeOverUnderPseudonyms_WithoutNotesHiddenAccountsOrComments()
    {
        using var h = new WallTestHarness();
        await DemoSourceScenario.SeedAsync(h);

        var result = await DemoSourceScenario.CopyAsync(h);

        await using var db = h.CreateContext();
        var main = await db.Boulders.SingleAsync(b => b.WallId == result.WallId && b.Name == "Crimp line");
        var attempts = await db.Attempts.Where(a => a.BoulderId == main.Id).ToListAsync();
        Assert.Equal(
            [AttemptType.Attempt, AttemptType.Attempt, AttemptType.Attempt, AttemptType.Attempt, AttemptType.Send],
            attempts.Select(a => a.Type).Order());
        Assert.Single(attempts.Select(a => a.UserId).Distinct());
        Assert.All(attempts, a => Assert.Null(a.Notes));
        var rating = await db.BoulderRatings.SingleAsync(r => r.BoulderId == main.Id);
        Assert.Equal((4, attempts[0].UserId), (rating.Stars, rating.UserId));

        var setter = await db.BoulderSetters.SingleAsync(x => x.BoulderId == main.Id);
        Assert.Equal(attempts[0].UserId, setter.UserId);
        Assert.Equal(2, result.Pseudonyms);
        Assert.False(await db.BoulderComments.AnyAsync(c => c.BoulderId == main.Id));
    }

    [Fact]
    public async Task ADemoWall_IsNotCopiedAgain_AndAMissingWallIsRefused()
    {
        using var h = new WallTestHarness();
        await DemoSourceScenario.SeedAsync(h);
        var result = await DemoSourceScenario.CopyAsync(h);

        await Assert.ThrowsAsync<UserFacingException>(() => DemoSourceScenario.CopyAsync(h, result.WallId));
        await Assert.ThrowsAsync<UserFacingException>(() => DemoSourceScenario.CopyAsync(h, Guid.NewGuid()));
    }
}
