// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Administrators decide version by version; nobody else can, and a withdrawn version is out of reach.</summary>
public sealed class TrainingReviewTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task AnAdministrator_ApprovesOrKeepsOutEachVersion()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var bundleId = await ConfirmedAsync(s);

        s.ActAs(s.Admin);
        var waiting = Assert.Single(await Review(s).ListAsync());
        Assert.Equal((bundleId, "OwnPhoto"), (waiting.BundleId, waiting.Source));
        Assert.True(await Review(s).ApproveAsync(bundleId));

        Assert.Empty(await Review(s).ListAsync());
        Assert.Equal(new TrainingReviewCounts(0, 1, 0, 0), await Review(s).CountsAsync());
        await using (var db = h.CreateContext())
        {
            var bundle = await db.TrainingBundles.SingleAsync();
            Assert.Equal(s.Admin.Id, bundle.ApprovedByUserId);
        }

        Assert.True(await Review(s).RejectAsync(bundleId));
        Assert.Equal(new TrainingReviewCounts(0, 0, 1, 0), await Review(s).CountsAsync());
        await using (var db = h.CreateContext())
        {
            var bundle = await db.TrainingBundles.SingleAsync();
            Assert.Equal((s.Admin.Id, (Guid?)null), (bundle.RejectedByUserId, bundle.ApprovedByUserId));
        }

        Assert.True(Assert.Single(await Review(s).ListAsync(decided: true)).Rejected);
    }

    [Fact]
    public async Task TheImage_IsTheBundleImage_AndAWithdrawnVersionIsOutOfReach()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var bundleId = await ConfirmedAsync(s);

        s.ActAs(s.Admin);
        var image = await Review(s).ImageAsync(bundleId);
        await using (var db = h.CreateContext())
        {
            var zip = (await s.Store.Files.ReadAsync((await db.TrainingBundles.SingleAsync()).File, CancellationToken.None))!;
            Assert.Equal(BundleZip.Read(zip)[BundleZip.ImageEntry], image);
        }

        s.ActAs(s.Trainer);
        await s.Bundles().WithdrawAsync((await ProjectOfAsync(bundleId)));
        s.ActAs(s.Admin);
        Assert.False(await Review(s).ApproveAsync(bundleId));
        Assert.Null(await Review(s).ImageAsync(bundleId));
        Assert.Equal(new TrainingReviewCounts(0, 0, 0, 1), await Review(s).CountsAsync());
    }

    [Fact]
    public async Task EachVersion_IsShownWithTheStatementItWasConfirmedWith()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        await s.Projects().SaveRightsAsync(id, new TrainingRights(TrainingSource.OpenLicence, null, "CC BY", "Attribution 4.0", "A. Climber", true));
        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));
        await s.Bundles().EditAgainAsync(id);
        await s.Projects().SaveRightsAsync(id, new TrainingRights(TrainingSource.Permission, "the gym owner", null, null, null, true));
        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));

        s.ActAs(s.Admin);
        Assert.Equal(2, Assert.Single(await Review(s).ListAsync()).Version);
        foreach (var bundleId in await BundleIdsAsync())
        {
            Assert.True(await Review(s).ApproveAsync(bundleId));
        }

        var versions = (await Review(s).ListAsync(decided: true)).OrderBy(v => v.Version).ToList();

        Assert.Equal(("OpenLicence", "CC BY", "A. Climber", (string?)null), (versions[0].Source, versions[0].LicenceName, versions[0].AuthorCredit, versions[0].Detail));
        Assert.Equal(("Permission", (string?)null, "the gym owner"), (versions[1].Source, versions[1].LicenceName, versions[1].Detail));

        s.ActAs(s.Trainer);
        await s.Bundles().WithdrawAsync(id);
        await using var db = h.CreateContext();
        Assert.All(await db.TrainingBundles.ToListAsync(), b => Assert.Null(b.Source ?? b.RightsDetail ?? b.LicenceText ?? b.AuthorCredit ?? b.LicenceName));
    }

    [Fact]
    public async Task ADamagedBundle_ShowsNoImage()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var bundleId = await ConfirmedAsync(s);
        await using (var db = h.CreateContext())
        {
            var bundle = await db.TrainingBundles.SingleAsync();
            bundle.File = await s.Store.Files.SaveAsync(Array.Empty<byte>().Concat(System.Text.Encoding.UTF8.GetBytes("not a zip")).ToArray(), ".zip", CancellationToken.None);
            await db.SaveChangesAsync();
        }

        s.ActAs(s.Admin);
        Assert.Null(await Review(s).ImageAsync(bundleId));
    }

    [Fact]
    public async Task ABundleWithoutItsImage_ShowsNoImage()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var bundleId = await ConfirmedAsync(s);
        using var zip = new MemoryStream();
        using (var archive = new System.IO.Compression.ZipArchive(zip, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            using var manifest = archive.CreateEntry(BundleZip.ManifestEntry).Open();
            manifest.Write("{}"u8);
        }

        await using (var db = h.CreateContext())
        {
            var bundle = await db.TrainingBundles.SingleAsync();
            bundle.File = await s.Store.Files.SaveAsync(zip.ToArray(), ".zip", CancellationToken.None);
            await db.SaveChangesAsync();
        }

        s.ActAs(s.Admin);
        Assert.Null(await Review(s).ImageAsync(bundleId));
    }

    [Fact]
    public async Task NobodyButAnAdministrator_Decides()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var bundleId = await ConfirmedAsync(s);

        foreach (var user in new[] { s.Trainer, s.Stranger })
        {
            s.ActAs(user);
            await Assert.ThrowsAnyAsync<UnauthorizedAccessException>(() => Review(s).ApproveAsync(bundleId));
            await Assert.ThrowsAnyAsync<UnauthorizedAccessException>(() => Review(s).ListAsync());
            await Assert.ThrowsAnyAsync<UnauthorizedAccessException>(() => Review(s).ImageAsync(bundleId));
        }

        s.ActAs(s.Admin);
        await Assert.ThrowsAnyAsync<Exception>(() => Review(s, s.Gate(TrainingScenario.Kiosk(h.WallId))).ApproveAsync(bundleId));
        await Assert.ThrowsAnyAsync<Exception>(() => Review(s, s.Gate(apiKey: TrainingScenario.ApiKey())).ApproveAsync(bundleId));
        await using var db = h.CreateContext();
        Assert.Null((await db.TrainingBundles.SingleAsync()).ApprovedAt);
    }

    private static TrainingReviewService Review(TrainingScenario s, TrainingGate? gate = null) =>
        new(s.Harness.DbContextFactory, gate ?? s.Gate(), s.Store, new TrainingReviewCache(), NullLogger<TrainingReviewService>.Instance);

    private async Task<Guid> ConfirmedAsync(TrainingScenario s)
    {
        var id = await s.ReadyAsync();
        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));
        await using var db = h.CreateContext();
        return (await db.TrainingBundles.SingleAsync(b => b.ProjectId == id)).Id;
    }

    private async Task<List<Guid>> BundleIdsAsync()
    {
        await using var db = h.CreateContext();
        return await db.TrainingBundles.Select(b => b.Id).ToListAsync();
    }

    private async Task<Guid> ProjectOfAsync(Guid bundleId)
    {
        await using var db = h.CreateContext();
        return (await db.TrainingBundles.SingleAsync(b => b.Id == bundleId)).ProjectId;
    }
}
