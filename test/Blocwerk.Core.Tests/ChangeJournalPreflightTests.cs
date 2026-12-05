// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The replay's preflight on the target: what the package never names (holds and boulders made there since the source's
/// copy), a look-over flag without findings and a 3D model that differs from the source's are reported, nothing else.
/// </summary>
public sealed class ChangeJournalPreflightTests : IDisposable
{
    private readonly ChangeJournalReplayFixture f = new();

    public void Dispose() => f.Dispose();

    [Fact]
    public async Task ATargetLikeTheSource_HasNoIssues()
    {
        var (s, package) = await TargetAsync();

        Assert.Empty(await PreflightAsync(s, package));
    }

    [Fact]
    public async Task AHoldAndABoulderMadeOnTheTarget_AreReportedAsLeftOnTheOldGeneration()
    {
        var (s, package) = await TargetAsync();
        var prodOnly = Guid.NewGuid();
        await using (var db = s.TargetFactory!.CreateDbContext())
        {
            db.Holds.Add(new Hold { Id = prodOnly, WallId = s.WallId, X = 0.5, Y = 0.5, Radius = 0.02, Generation = 0 });
            db.BoulderHolds.Add(new BoulderHold { BoulderId = s.BoulderId, HoldId = prodOnly });
            await db.SaveChangesAsync();
        }

        var issues = await PreflightAsync(s, package);

        Assert.Equal(["hold-left-on-old-generation", "boulder-on-retired-hold"], issues.Select(i => i.Kind));
        Assert.Equal([prodOnly.ToString()], issues[0].Ids);
        Assert.Equal([s.BoulderId.ToString()], issues[1].Ids);
    }

    [Fact]
    public async Task AHoldMadeOnTheTarget_OnARePhotographedPanel_IsReported_ButItsHistoryIsNot()
    {
        var (s, package) = await TargetAsync();
        var prodOnly = Guid.NewGuid();
        await using (var db = s.TargetFactory!.CreateDbContext())
        {
            // The centre's photo on the target: an older row (history) and the live one the package replaces.
            var history = new WallPanel { WallId = s.WallId, Col = 0, Row = 0, Generation = -1, Photo = [7], PhotoContentType = "image/jpeg" };
            var live = new WallPanel { WallId = s.WallId, Col = 0, Row = 0, Generation = 0, Photo = [8], PhotoContentType = "image/jpeg" };
            db.WallPanels.AddRange(history, live);
            db.Holds.Add(new Hold { WallId = s.WallId, WallPanelId = history.Id, X = 0.3, Y = 0.3, Radius = 0.02, Generation = -1 });
            db.Holds.Add(new Hold { WallId = s.WallId, X = 0.4, Y = 0.4, Radius = 0.02, Generation = -1 });
            db.Holds.Add(new Hold { Id = prodOnly, WallId = s.WallId, WallPanelId = live.Id, X = 0.5, Y = 0.5, Radius = 0.02, Generation = 0 });
            await db.SaveChangesAsync();
        }

        var issue = Assert.Single(await PreflightAsync(s, package));

        Assert.Equal("hold-left-on-old-generation", issue.Kind);
        Assert.Equal([prodOnly.ToString()], issue.Ids);
    }

    [Fact]
    public async Task AWallAtAnotherGenerationHere_IsReportedAsNotCovered()
    {
        var (s, package) = await TargetAsync();
        await using (var db = s.TargetFactory!.CreateDbContext())
        {
            (await db.Walls.FindAsync(s.WallId))!.CurrentGeneration = 5;
            await db.SaveChangesAsync();
        }

        var issue = Assert.Single(await PreflightAsync(s, package));

        Assert.Equal("batches-not-covered", issue.Kind);
    }

    [Fact]
    public async Task AShareTokenTheTargetHasOtherwise_IsAnExplainedConflict()
    {
        var (s, package) = await TargetAsync();
        await using (var db = s.TargetFactory!.CreateDbContext())
        {
            (await db.Walls.FindAsync(s.WallId))!.ShareToken = "production-token";
            await db.SaveChangesAsync();
        }

        package.Entries.Add(new ChangeJournalPackageEntry
        {
            BatchId = package.Batches[^1].Id, Seq = 998, EntityType = nameof(Wall), Op = ChangeJournalOp.Update,
            KeyJson = $$"""{"Id":"{{s.WallId}}"}""", BeforeJson = """{"ShareToken":null}""", AfterJson = """{"ShareToken":"rehearsal-token"}""",
        });

        var issue = Assert.Single(await PreflightAsync(s, package));

        Assert.Equal(("wall-token-difference", (Guid?)s.WallId), (issue.Kind, issue.WallId));
    }

    [Fact]
    public async Task APackageLeavingTheWallFlagged_IsReported()
    {
        var (s, package) = await TargetAsync();
        package.Entries.Add(new ChangeJournalPackageEntry
        {
            BatchId = package.Batches[^1].Id, Seq = 999, EntityType = nameof(Wall), Op = ChangeJournalOp.Update,
            KeyJson = $$"""{"Id":"{{s.WallId}}"}""", BeforeJson = """{"LookOverPendingSince":null}""",
            AfterJson = """{"LookOverPendingSince":"2026-12-06T10:00:00+00:00"}""",
        });

        var issue = Assert.Single(await PreflightAsync(s, package));

        Assert.Equal(("look-over-without-findings", (Guid?)s.WallId), (issue.Kind, issue.WallId));
    }

    [Fact]
    public async Task AnotherActiveModelOnTheSource_IsReported()
    {
        var (s, package) = await TargetAsync();
        Assert.Equal(new Dictionary<Guid, Guid?> { [s.WallId] = null }, package.SourceActiveModelIds);
        package.SourceActiveModelIds![s.WallId] = Guid.NewGuid();

        var issue = Assert.Single(await PreflightAsync(s, package));

        Assert.Equal("active-model-differs", issue.Kind);
    }

    [Fact]
    public async Task TheAdminReplay_CarriesThePreflight()
    {
        var s = await f.RunUpdateAsync(TouchupMode.Service);
        var package = await f.ExportAsync([await f.WallUpdateBatchIdAsync(s.WallId)]);
        package.SourceActiveModelIds![s.WallId] = Guid.NewGuid();
        var service = await AdminServiceAsync();

        var report = await service.ReplayAsync(package, dryRun: true, force: false, default);

        Assert.Equal("active-model-differs", Assert.Single(report.Preflight!).Kind);
    }

    /// <summary>An update on the source, exported, and a target with the source's base state.</summary>
    private async Task<(ChangeJournalReplayScenario S, ChangeJournalPackage Package)> TargetAsync()
    {
        var s = await f.RunUpdateAsync(TouchupMode.Service);
        var package = await f.ExportAsync([await f.WallUpdateBatchIdAsync(s.WallId)]);
        await f.ReplayAsync(s, package, dryRun: true);
        return (s, package);
    }

    private async Task<ChangeJournalAdminService> AdminServiceAsync()
    {
        var admin = new User { Identifier = "admin@test", DisplayName = "Admin", Role = IdentityRole.Admin };
        await using (var db = f.CreateContext())
        {
            db.Users.Add(admin);
            await db.SaveChangesAsync();
        }

        var currentUser = Substitute.For<ICurrentUserService>();
        currentUser.GetCurrentUserAsync().Returns(_ => Task.FromResult(admin));
        return new ChangeJournalAdminService(
            new TestRootDbContextFactory(f.ConnectionString),
            currentUser,
            new ChangeJournalExporter(f.Factory),
            new ChangeJournalReplayer(f.Factory, f.Journal),
            new ChangeJournalReverter(f.Factory, f.Journal),
            NullLogger<ChangeJournalAdminService>.Instance);
    }

    private static async Task<List<ChangeJournalPreflightIssue>> PreflightAsync(ChangeJournalReplayScenario s, ChangeJournalPackage package)
    {
        await using var db = s.TargetFactory!.CreateDbContext();
        return await ChangeJournalPreflight.RunAsync(db, package, default);
    }
}
