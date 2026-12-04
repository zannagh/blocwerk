// <copyright file="UnchangedLooksTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.LookOver;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static Blocwerk.Core.Tests.LookOver.LookOverFixture;

namespace Blocwerk.Core.Tests.LookOver;

/// <summary>
/// Working out which holds look unchanged never leaves the look-over "still checking" for good: a hold that cannot be
/// judged is asked alone while the others are saved, the list waits only for what the check takes, and only one check
/// of a wall runs at a time, whoever starts it.
/// </summary>
public class UnchangedLooksTests
{
    private static readonly LookVerdict Same = new(0.95, 0.1, 3);

    [Fact]
    public async Task AHoldThatCannotBeJudged_IsAskedAlone_AndWhatWasWorkedOutIsSaved()
    {
        using var h = new WallTestHarness();
        var k = await KeptHoldFixture.ApplyAsync(h);
        var bad = await KeptHoldFixture.FindingOfAsync(h, k.UnusedId);
        var good = await AddCandidateLikeAsync(h, bad);

        await using (var db = h.CreateContext())
        {
            var marked = await UnchangedLooks.MarkAsync(db, k.Wall.WallId, NullLogger.Instance, CancellationToken.None, f =>
                f.Id == bad.Id ? throw new InvalidOperationException("a photo that does not decode") : Task.FromResult<LookVerdict?>(Same));
            Assert.Equal(1, marked);
        }

        var findings = await FindingsAsync(h, k.Wall.WallId);
        Assert.Equal((false, true), (findings.Single(f => f.Id == bad.Id).LooksUnchanged, findings.Single(f => f.Id == good).LooksUnchanged));
        await using var check = h.CreateContext();
        Assert.Empty(await UnchangedLooks.Unmarked(check, k.Wall.WallId).ToListAsync());
    }

    [Fact]
    public async Task AKeptHoldWithoutAPanel_IsNotLeftWaitingForACheckThatNeverTakesIt()
    {
        using var h = new WallTestHarness();
        var k = await KeptHoldFixture.ApplyAsync(h);
        var finding = await KeptHoldFixture.FindingOfAsync(h, k.UnusedId);
        await using (var db = h.CreateContext())
        {
            await db.WallLookOverFindings.Where(f => f.Id == finding.Id).ExecuteUpdateAsync(s => s.SetProperty(f => f.PanelId, (Guid?)null));
        }

        var view = (await Service(h).ListAsync(k.Wall.WallId)).Single(v => v.Id == finding.Id);

        Assert.False(view.LookPending);
    }

    [Fact]
    public async Task WhileACheckOfTheWallRuns_ASecondDoesNotStart()
    {
        using var h = new WallTestHarness();
        var k = await KeptHoldFixture.ApplyAsync(h);
        var entered = new TaskCompletionSource();
        var release = new TaskCompletionSource<LookVerdict?>();

        var first = UnchangedLooks.MarkOnceAsync(() => Task.FromResult(h.CreateContext()), k.Wall.WallId, NullLogger.Instance, CancellationToken.None, _ =>
        {
            entered.TrySetResult();
            return release.Task;
        });
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
        var second = await UnchangedLooks.MarkOnceAsync(() => Task.FromResult(h.CreateContext()), k.Wall.WallId, NullLogger.Instance, CancellationToken.None, _ => Task.FromResult<LookVerdict?>(Same));
        release.SetResult(Same);

        Assert.Null(second);
        Assert.Equal(1, await first);
    }

    /// <summary>A second hold the update could not find and no boulder uses, a copy of <paramref name="like"/>'s finding.</summary>
    private static async Task<Guid> AddCandidateLikeAsync(WallTestHarness h, WallLookOverFinding like)
    {
        await using var db = h.CreateContext();
        var copy = new WallLookOverFinding
        {
            WallId = like.WallId, SessionId = like.SessionId, Generation = like.Generation, Kind = LookOverFindingKind.NotFound,
            OldHoldId = like.OldHoldId, HoldId = like.HoldId, PanelId = like.PanelId, X = like.X, Y = like.Y, Radius = like.Radius, HoldKept = true,
        };
        db.WallLookOverFindings.Add(copy);
        await db.SaveChangesAsync();
        return copy.Id;
    }
}
