// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Blocwerk.Core.WallTraining.Export;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>The training download: only approved versions, every format, the split kept, withdrawn ones named.</summary>
public sealed class TrainingExportTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task ADownload_HoldsOnlyApprovedVersions_InEveryFormat()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var approved = await ConfirmedAsync(s, seed: 1, approve: true);
        var waiting = await ConfirmedAsync(s, seed: 2, approve: false);

        s.ActAs(s.Admin);
        var (summary, files) = await DownloadAsync(s, since: null);

        Assert.Equal((1, 0), (summary.Bundles, summary.Withdrawn));
        Assert.Contains($"bundles/{approved}.zip", files.Keys);
        Assert.DoesNotContain(files.Keys, name => name.Contains(waiting.ToString()));
        var split = Assert.Single(JsonDocument.Parse(files["split.json"]).RootElement.EnumerateArray()).GetProperty("split").GetString()!;
        Assert.Contains($"images/{split}/{approved}.jpg", files.Keys);
        Assert.Equal(2, Encoding.UTF8.GetString(files[$"labels/{split}/{approved}.txt"]).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Equal(2, JsonDocument.Parse(files[$"coco/{split}.json"]).RootElement.GetProperty("annotations").GetArrayLength());
        Assert.Contains("data.yaml", files.Keys);
        Assert.Equal(1, JsonDocument.Parse(files["report.json"]).RootElement.GetProperty("photos").GetInt32());

        BundleZip.Read(files[$"bundles/{approved}.zip"]);
        await using var db = h.CreateContext();
        Assert.Equal(split, (await db.TrainingSplits.SingleAsync()).Split);
        Assert.Single(await db.TrainingExports.ToListAsync());
    }

    [Fact]
    public async Task TheNextDownload_TakesWhatChangedSince_AndNamesWithdrawnVersionsWithTheirHashes()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var first = await ConfirmedAsync(s, seed: 1, approve: true);
        s.ActAs(s.Admin);
        var (earlier, _) = await DownloadAsync(s, since: null);

        s.ActAs(s.Trainer);
        await using (var db = h.CreateContext())
        {
            await s.Bundles().WithdrawAsync((await db.TrainingBundles.SingleAsync(b => b.Id == first)).ProjectId);
        }

        var second = await ConfirmedAsync(s, seed: 2, approve: true);
        s.ActAs(s.Admin);
        var (later, files) = await DownloadAsync(s, since: earlier.Until);

        Assert.Equal((1, 1), (later.Bundles, later.Withdrawn));
        Assert.Contains($"bundles/{second}.zip", files.Keys);
        var withdrawn = Assert.Single(JsonDocument.Parse(files["withdrawn.json"]).RootElement.EnumerateArray());
        Assert.Equal(first, withdrawn.GetProperty("bundle").GetGuid());
        Assert.False(string.IsNullOrEmpty(withdrawn.GetProperty("sha256").GetString()));
    }

    [Fact]
    public async Task BlurryPhotos_AreLeftOut_AndNamedInTheReport()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var approved = await ConfirmedAsync(s, seed: 1, approve: true);
        s.Settings.Training.ExportMinSharpness = double.MaxValue;

        s.ActAs(s.Admin);
        var (summary, files) = await DownloadAsync(s, since: null);

        Assert.Equal(0, summary.Bundles);
        Assert.Equal(approved, JsonDocument.Parse(files["report.json"]).RootElement.GetProperty("leftOutBlurry")[0].GetGuid());
    }

    [Fact]
    public async Task OnlyAnAdministrator_Downloads()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await ConfirmedAsync(s, seed: 1, approve: true);

        foreach (var user in new[] { s.Trainer, s.Stranger })
        {
            s.ActAs(user);
            await Assert.ThrowsAnyAsync<UnauthorizedAccessException>(() => Export(s).WriteAsync(new MemoryStream(), null));
        }

        s.ActAs(s.Admin);
        await Assert.ThrowsAnyAsync<Exception>(() => Export(s, s.Gate(apiKey: TrainingScenario.ApiKey())).WriteAsync(new MemoryStream(), null));
        await using var db = h.CreateContext();
        Assert.Empty(await db.TrainingExports.ToListAsync());
    }

    private static TrainingExportService Export(TrainingScenario s, TrainingGate? gate = null) =>
        new(s.Harness.DbContextFactory, gate ?? s.Gate(), s.Store, s.Settings, NullLogger<TrainingExportService>.Instance);

    private static async Task<(TrainingExportSummary Summary, Dictionary<string, byte[]> Files)> DownloadAsync(TrainingScenario s, DateTimeOffset? since)
    {
        using var output = new MemoryStream();
        var summary = await Export(s).WriteAsync(output, since);
        using var zip = new ZipArchive(new MemoryStream(output.ToArray()), ZipArchiveMode.Read);
        var files = zip.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var stream = e.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        });
        return (summary, files);
    }

    private async Task<Guid> ConfirmedAsync(TrainingScenario s, int seed, bool approve)
    {
        s.ActAs(s.Trainer);
        var id = await s.ReadyAsync(seed);
        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));
        await using var db = h.CreateContext();
        var bundleId = (await db.TrainingBundles.SingleAsync(b => b.ProjectId == id)).Id;
        if (approve)
        {
            s.ActAs(s.Admin);
            await new TrainingReviewService(h.DbContextFactory, s.Gate(), s.Store, NullLogger<TrainingReviewService>.Instance).ApproveAsync(bundleId);
            s.ActAs(s.Trainer);
        }

        return bundleId;
    }
}
