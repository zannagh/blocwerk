// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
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
        const string all = "holds,outlines,directions";
        Assert.Equal(all, Said(JsonDocument.Parse(files["split.json"]).RootElement[0].GetProperty("trainFor")));
        Assert.Equal(all, Said(JsonDocument.Parse(files[$"coco/{split}.json"]).RootElement.GetProperty("images")[0].GetProperty("train_for")));
        Assert.Equal(all, Said(JsonDocument.Parse(files["label-studio/tasks-01.json"]).RootElement[0].GetProperty("data").GetProperty("trainFor")));
        Assert.Equal(0, JsonDocument.Parse(files["report.json"]).RootElement.GetProperty("photosForHoldsOnly").GetInt32());
        Assert.Equal(2, Encoding.UTF8.GetString(files[$"labels/{split}/{approved}.txt"]).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Equal(2, JsonDocument.Parse(files[$"coco/{split}.json"]).RootElement.GetProperty("annotations").GetArrayLength());
        var task = Assert.Single(JsonDocument.Parse(files["label-studio/tasks-01.json"]).RootElement.EnumerateArray());
        Assert.Equal($"/data/local-files/?d=images/{split}/{approved}.jpg", task.GetProperty("data").GetProperty("image").GetString());
        Assert.Equal(2, task.GetProperty("annotations")[0].GetProperty("result").GetArrayLength());
        Assert.NotEqual(0, task.GetProperty("predictions")[0].GetProperty("result").GetArrayLength());
        Assert.Contains("label-studio/config.xml", files.Keys);
        Assert.Contains("data.yaml", files.Keys);
        Assert.Equal(1, JsonDocument.Parse(files["report.json"]).RootElement.GetProperty("photos").GetInt32());

        BundleZip.Read(files[$"bundles/{approved}.zip"]);
        Assert.Contains("images/test/", files.Keys);
        Assert.Contains("labels/val/", files.Keys);
        await using var db = h.CreateContext();
        Assert.Equal(split, (await db.TrainingSplits.SingleAsync()).Split);
        Assert.Single(await db.TrainingExports.ToListAsync());
    }

    /// <summary>A tag alone would not keep the outlines out of a training that reads only the label files.</summary>
    [Fact]
    public async Task APhotoUnderTheFirstStatement_GivesBoxesToEveryLabelFile_AndTheDownloadSaysSo()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var old = await ConfirmedAsync(s, seed: 1, approve: true, statement: 1);
        s.ActAs(s.Admin);

        var (_, files) = await DownloadAsync(s, since: null);

        var entry = JsonDocument.Parse(files["split.json"]).RootElement[0];
        var split = entry.GetProperty("split").GetString()!;
        Assert.Equal("holds", Said(entry.GetProperty("trainFor")));
        var annotations = JsonDocument.Parse(files[$"coco/{split}.json"]).RootElement.GetProperty("annotations").EnumerateArray().ToList();
        Assert.Equal(2, annotations.Count);
        Assert.All(annotations, a => Assert.False(a.TryGetProperty("segmentation", out _)));
        Assert.All(annotations, a => Assert.Equal(4, a.GetProperty("bbox").GetArrayLength()));

        // The class and four corners.
        var lines = Encoding.UTF8.GetString(files[$"labels/{split}/{old}.txt"]).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.All(lines, line => Assert.Equal(9, line.Split(' ').Length));
        var tasks = Encoding.UTF8.GetString(files["label-studio/tasks-01.json"]);
        Assert.Contains("rectanglelabels", tasks, StringComparison.Ordinal);
        Assert.DoesNotContain("polygonlabels", tasks, StringComparison.Ordinal);
        Assert.StartsWith("1 of the 1 photos", Encoding.UTF8.GetString(files["README.txt"]), StringComparison.Ordinal);
        Assert.Equal(1, JsonDocument.Parse(files["report.json"]).RootElement.GetProperty("photosForHoldsOnly").GetInt32());

        // The frozen bundle stays as it is, with the text that was accepted.
        var document = JsonSerializer.Deserialize<BundleDocument>(BundleZip.Read(files[$"bundles/{old}.zip"])[BundleZip.BundleEntry], BundleZip.Json)!;
        Assert.All(document.Holds, x => Assert.True(x.Outline.Length > 4));
        Assert.Equal((1, TrainingStatement.FirstText), (document.Rights.StatementVersion, document.Rights.StatementText));
    }

    /// <summary>Edited again and sent from the website, where the new text is accepted: the new version is for all three.</summary>
    [Fact]
    public async Task ConfirmedAgainUnderTheNewStatement_ThePhotoIsForAllThree()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await ConfirmedAsync(s, seed: 1, approve: true, statement: 1);
        Guid id;
        await using (var db = h.CreateContext())
        {
            id = (await db.TrainingProjects.SingleAsync()).Id;
        }

        await s.Bundles().EditAgainAsync(id);
        Assert.Equal("holds", string.Join(',', TrainingPurposes.Of((await s.DocumentAsync(id)).Rights.StatementVersion)));

        await s.Projects().SaveRightsAsync(id, new TrainingRights(TrainingSource.OwnPhoto, null, null, null, null, true));
        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));

        var rights = (await s.DocumentAsync(id)).Rights;
        Assert.Equal((TrainingStatement.Version, TrainingStatement.Text), (rights.StatementVersion, rights.StatementText));
        Assert.Equal(3, TrainingPurposes.Of(rights.StatementVersion).Count);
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
    public async Task AStoredSplit_IsNeverRewritten_AndALaterLikePhotoTakesIt()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var first = await ConfirmedAsync(s, seed: 1, approve: true);
        s.ActAs(s.Admin);
        var (earlier, _) = await DownloadAsync(s, since: null);
        TrainingSplit stored;
        await using (var db = h.CreateContext())
        {
            stored = await db.TrainingSplits.AsNoTracking().SingleAsync();
        }

        // A later photo whose hash is one bit away from the first one's.
        var second = await ConfirmedAsync(s, seed: 2, approve: true);
        await using (var db = h.CreateContext())
        {
            var project = await db.TrainingProjects.SingleAsync(p => p.Id == db.TrainingBundles.Single(b => b.Id == second).ProjectId);
            project.SimilarityHash = stored.SimilarityHash ^ 1;
            await db.SaveChangesAsync();
        }

        s.ActAs(s.Admin);
        var (_, files) = await DownloadAsync(s, since: earlier.Until);

        Assert.Contains($"images/{stored.Split}/{second}.jpg", files.Keys);
        await using var check = h.CreateContext();
        var rows = await check.TrainingSplits.AsNoTracking().ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal(stored.Split, r.Split));
        Assert.Equal(stored.AssignedAt, rows.Single(r => r.ProjectId == stored.ProjectId).AssignedAt);
        Assert.NotEqual(Guid.Empty, first);
    }

    [Fact]
    public async Task ADamagedBundle_IsLeftOut_AndTheRestOfTheDownloadGoesOn()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var damaged = await ConfirmedAsync(s, seed: 1, approve: true);
        var fine = await ConfirmedAsync(s, seed: 2, approve: true);
        await using (var db = h.CreateContext())
        {
            var bundle = await db.TrainingBundles.SingleAsync(b => b.Id == damaged);
            bundle.File = await s.Store.Files.SaveAsync(Encoding.UTF8.GetBytes("not a zip"), ".zip", CancellationToken.None);
            await db.SaveChangesAsync();
        }

        s.ActAs(s.Admin);
        var (summary, files) = await DownloadAsync(s, since: null);

        Assert.Equal(1, summary.Bundles);
        Assert.Contains($"bundles/{fine}.zip", files.Keys);
        Assert.Equal(damaged, JsonDocument.Parse(files["report.json"]).RootElement.GetProperty("leftOutDamaged")[0].GetGuid());
    }

    [Fact]
    public async Task ABundleWhoseImageCannotBeDecoded_IsLeftOut_AndTheDownloadIsRecorded()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var broken = await ConfirmedAsync(s, seed: 1, approve: true);
        var fine = await ConfirmedAsync(s, seed: 2, approve: true);
        await using (var db = h.CreateContext())
        {
            // A sound zip and manifest whose image is not an image, on a photo checked by area (so it gets painted).
            var bundle = await db.TrainingBundles.SingleAsync(b => b.Id == broken);
            var files = BundleZip.Read((await s.Store.Files.ReadAsync(bundle.File, CancellationToken.None))!);
            var document = JsonSerializer.Deserialize<BundleDocument>(files[BundleZip.BundleEntry], BundleZip.Json)! with
            {
                WholeImageChecked = false,
                Areas = [new BundleArea(Guid.NewGuid(), "Checked", null, [[0, 0], [100, 0], [100, 100], [0, 100]], false, null)],
            };
            var zip = BundleZip.Write(document, Encoding.UTF8.GetBytes("not an image"), Encoding.UTF8.GetString(files[BundleZip.ProposalEntry]));
            bundle.File = await s.Store.Files.SaveAsync(zip, ".zip", CancellationToken.None);
            await db.SaveChangesAsync();
        }

        s.ActAs(s.Admin);
        var (summary, files2) = await DownloadAsync(s, since: null);

        Assert.Equal(1, summary.Bundles);
        Assert.Contains($"bundles/{fine}.zip", files2.Keys);
        Assert.Equal(broken, JsonDocument.Parse(files2["report.json"]).RootElement.GetProperty("leftOutDamaged")[0].GetGuid());
        await using var check = h.CreateContext();
        Assert.Equal(1, (await check.TrainingExports.SingleAsync()).Bundles);
    }

    [Fact]
    public async Task ABundleThatFailsToFrameInAnyWay_IsLeftOut()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var odd = await ConfirmedAsync(s, seed: 1, approve: true);
        await ConfirmedAsync(s, seed: 2, approve: true);
        await using (var db = h.CreateContext())
        {
            // A checked hold without a single outline point: framing it fails with something other than bad data.
            var bundle = await db.TrainingBundles.SingleAsync(b => b.Id == odd);
            var files = BundleZip.Read((await s.Store.Files.ReadAsync(bundle.File, CancellationToken.None))!);
            var document = JsonSerializer.Deserialize<BundleDocument>(files[BundleZip.BundleEntry], BundleZip.Json)!;
            document = document with { Holds = [document.Holds[0] with { Outline = [], Checked = true }] };
            var zip = BundleZip.Write(document, files[BundleZip.ImageEntry], Encoding.UTF8.GetString(files[BundleZip.ProposalEntry]));
            bundle.File = await s.Store.Files.SaveAsync(zip, ".zip", CancellationToken.None);
            await db.SaveChangesAsync();
        }

        s.ActAs(s.Admin);
        var (summary, files2) = await DownloadAsync(s, since: null);

        Assert.Equal(1, summary.Bundles);
        Assert.Equal(odd, JsonDocument.Parse(files2["report.json"]).RootElement.GetProperty("leftOutDamaged")[0].GetGuid());
    }

    [Fact]
    public async Task ASecondDownloadAtTheSameTime_IsRefused()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await ConfirmedAsync(s, seed: 1, approve: true);
        s.ActAs(s.Admin);
        var slow = new HeldWriteStream();

        // On the thread pool: the zip writes synchronously, and a held write must not block the test's own threads.
        var first = Task.Run(() => Export(s).WriteAsync(slow, null));
        try
        {
            await slow.Writing.Task.WaitAsync(TimeSpan.FromSeconds(30));
            var second = await Assert.ThrowsAsync<TrainingRefusedException>(() => Export(s).WriteAsync(new MemoryStream(), null));
            Assert.Equal(TrainingExportService.BusyMessage, second.Message);
        }
        finally
        {
            slow.Release();
        }

        await first.WaitAsync(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task TheSplitsAreStored_BeforeAnythingIsStreamed()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await ConfirmedAsync(s, seed: 1, approve: true);
        s.ActAs(s.Admin);

        await Assert.ThrowsAnyAsync<IOException>(() => Export(s).WriteAsync(new BrokenStream(), null));

        await using (var db = h.CreateContext())
        {
            Assert.Single(await db.TrainingSplits.ToListAsync());
        }

        // The failed download let go: the next one runs.
        var (summary, _) = await DownloadAsync(s, since: null);
        Assert.Equal(1, summary.Bundles);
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

    private static string Said(JsonElement purposes) => string.Join(',', purposes.EnumerateArray().Select(p => p.GetString()));

    private async Task<Guid> ConfirmedAsync(TrainingScenario s, int seed, bool approve, int statement = TrainingStatement.Version)
    {
        s.ActAs(s.Trainer);
        var id = await s.ReadyAsync(seed);
        await s.Projects().SaveRightsAsync(id, new TrainingRights(TrainingSource.OwnPhoto, null, null, null, null, true) { StatementVersion = statement });
        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));
        await using var db = h.CreateContext();
        var bundleId = (await db.TrainingBundles.SingleAsync(b => b.ProjectId == id)).Id;
        if (approve)
        {
            s.ActAs(s.Admin);
            await new TrainingReviewService(h.DbContextFactory, s.Gate(), s.Store, new TrainingReviewCache(), NullLogger<TrainingReviewService>.Instance).ApproveAsync(bundleId);
            s.ActAs(s.Trainer);
        }

        return bundleId;
    }
}
