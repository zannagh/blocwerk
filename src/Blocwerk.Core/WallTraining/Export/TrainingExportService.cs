// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.WallTraining.Bundles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.WallTraining.Export;

public sealed partial class TrainingExportService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    TrainingGate gate,
    TrainingFileStore store,
    BlocwerkSettings settings,
    ILogger<TrainingExportService> logger,
    TimeProvider? time = null) : ITrainingExportService
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;

    public async Task EnsureAllowedAsync(CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await gate.AdminAsync(db, ct);
    }

    public const string BusyMessage = "Another training download is being made. Try again when it is done.";

    // One download at a time in this app; a second app instance meets the serializable reservation instead.
    private static readonly SemaphoreSlim Running = new(1, 1);

    public async Task<TrainingExportSummary> WriteAsync(Stream output, DateTimeOffset? since, CancellationToken ct = default)
    {
        if (!await Running.WaitAsync(0, ct))
        {
            throw new TrainingRefusedException(BusyMessage);
        }

        try
        {
            return await WriteOnceAsync(output, since, ct);
        }
        finally
        {
            Running.Release();
        }
    }

    private async Task<TrainingExportSummary> WriteOnceAsync(Stream output, DateTimeOffset? since, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var admin = await gate.AdminAsync(db, ct);
        var until = clock.GetUtcNow();
        var report = new ExportReport(since, until);

        // What goes out and its splits are read, decided and stored before anything is streamed, so no download can
        // carry a split that is then refused.
        var (photos, withdrawn, plan, exportId) = await ReserveAsync(db, admin.Id, since, until, ct);
        report.SplitConflicts.AddRange(photos.Where(p => plan.LeftOut.Contains(p.ProjectId)).Select(p => p.BundleId));

        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            var coco = new Dictionary<string, CocoWriter>();
            var labelStudio = new LabelStudioWriter();
            var credits = new StringBuilder();
            foreach (var split in new[] { TrainingSplitPlanner.Train, TrainingSplitPlanner.Val, TrainingSplitPlanner.Test })
            {
                // Empty folders too, so the YOLO layout in data.yaml exists whatever this download holds.
                zip.CreateEntry($"images/{split}/");
                zip.CreateEntry($"labels/{split}/");
            }

            foreach (var photo in photos.Where(p => !plan.LeftOut.Contains(p.ProjectId)))
            {
                await WritePhotoAsync(db, zip, photo, plan, coco, labelStudio, credits, report, ct);
            }

            foreach (var (name, text) in coco.Select(c => ($"coco/{c.Key}.json", c.Value.Write())))
            {
                await AddAsync(zip, name, text, ct);
            }

            foreach (var (name, content) in labelStudio.Finish())
            {
                await AddAsync(zip, name, content, ct);
            }

            await AddAsync(zip, "data.yaml", YoloLabels.DataYaml(), ct);
            await AddAsync(zip, "credits.txt", credits.ToString(), ct);
            await AddAsync(zip, "README.txt", report.Readme(), ct);
            await AddAsync(zip, "split.json", Json(photos.Where(p => report.Exported.Contains(p.BundleId)).Select(p => new { bundle = p.BundleId, project = p.ProjectId, group = plan.Groups[p.ProjectId], split = plan.Splits[p.ProjectId], trainFor = report.TrainFor[p.BundleId] })), ct);
            await AddAsync(zip, "withdrawn.json", Json(withdrawn), ct);
            await AddAsync(zip, "report.json", Json(report.Finish(withdrawn.Count)), ct);
        }

        await db.TrainingExports.Where(e => e.Id == exportId)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.Bundles, report.Exported.Count).SetProperty(e => e.Withdrawn, withdrawn.Count), ct);
        logger.LogInformation("Training download by {AdminId}: {Bundles} photos, {Withdrawn} withdrawn.", admin.Id, report.Exported.Count, withdrawn.Count);
        return new TrainingExportSummary(until, report.Exported.Count, withdrawn.Count);
    }

    public async Task<IReadOnlyList<TrainingExportItem>> RecentAsync(CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await gate.AdminAsync(db, ct);
        var rows = await db.TrainingExports.AsNoTracking()
            .Select(e => new TrainingExportItem(e.At, e.Since, e.Until, e.Bundles, e.Withdrawn))
            .ToListAsync(ct);
        return [.. rows.OrderByDescending(e => e.At).Take(10)];
    }

    private async Task WritePhotoAsync(
        BlocwerkDbContext db,
        ZipArchive zip,
        ExportPhoto photo,
        TrainingSplitPlan plan,
        Dictionary<string, CocoWriter> coco,
        LabelStudioWriter labelStudio,
        StringBuilder credits,
        ExportReport report,
        CancellationToken ct)
    {
        if (photo.Sharpness < settings.Training.ExportMinSharpness)
        {
            report.Blurry.Add(photo.BundleId);
            return;
        }

        // Withdrawn while this download ran: it does not go out.
        if (!await db.TrainingBundles.AnyAsync(b => b.Id == photo.BundleId && b.WithdrawnAt == null, ct))
        {
            report.WithdrawnMeanwhile.Add(photo.BundleId);
            return;
        }

        if (await store.Files.ReadAsync(photo.File, ct) is not { } bundleZip)
        {
            report.Missing.Add(photo.BundleId);
            return;
        }

        if (Open(photo.BundleId, bundleZip) is not { } opened)
        {
            // A damaged bundle is left out and named; the rest of the download goes on.
            report.Damaged.Add(photo.BundleId);
            return;
        }

        var (bundle, frame) = opened;
        var split = plan.Splits[photo.ProjectId];
        await AddAsync(zip, $"bundles/{photo.BundleId}.zip", bundleZip, ct);
        await AddAsync(zip, $"images/{split}/{photo.BundleId}.jpg", frame.Image, ct);
        await AddAsync(zip, $"labels/{split}/{photo.BundleId}.txt", YoloLabels.Write(frame), ct);
        (coco.TryGetValue(split, out var writer) ? writer : coco[split] = new CocoWriter()).Add($"images/{split}/{photo.BundleId}.jpg", frame);
        if (labelStudio.Add($"images/{split}/{photo.BundleId}.jpg", photo.BundleId, split, frame, bundle.Model?.Name) is { } tasks)
        {
            await AddAsync(zip, tasks.Name, tasks.Content, ct);
        }

        if (bundle.Rights.AuthorCredit is { } credit)
        {
            credits.Append($"{photo.BundleId}: {credit} ({bundle.Rights.LicenceName})\n");
        }

        report.Add(photo.BundleId, split, frame);
    }

    // Whatever goes wrong with one bundle (zip, JSON, image, an encoder) leaves out that bundle only.
    private (BundleDocument Bundle, ExportFrame Frame)? Open(Guid bundleId, byte[] bundleZip)
    {
        try
        {
            var files = BundleZip.Read(bundleZip);
            return files.TryGetValue(BundleZip.BundleEntry, out var json) && files.TryGetValue(BundleZip.ImageEntry, out var image)
                && JsonSerializer.Deserialize<BundleDocument>(json, BundleZip.Json) is { Image: not null } bundle
                ? (bundle, ExportFramer.Frame(bundle, image, Proposal(files)))
                : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Training bundle {BundleId} cannot be read and was left out of a download.", bundleId);
            return null;
        }
    }

    private static TrainingLabels Proposal(IReadOnlyDictionary<string, byte[]> files) =>
        TrainingLabels.Parse(files.TryGetValue(BundleZip.ProposalEntry, out var json) ? Encoding.UTF8.GetString(json) : null);

    private static async Task AddAsync(ZipArchive zip, string name, string text, CancellationToken ct) =>
        await AddAsync(zip, name, Encoding.UTF8.GetBytes(text), ct);

    private static async Task AddAsync(ZipArchive zip, string name, byte[] bytes, CancellationToken ct)
    {
        var entry = zip.CreateEntry(name, name.EndsWith(".jpg", StringComparison.Ordinal) || name.EndsWith(".zip", StringComparison.Ordinal)
            ? CompressionLevel.NoCompression
            : CompressionLevel.Optimal);
        await using var stream = entry.Open();
        await stream.WriteAsync(bytes, ct);
    }

    private static string Json(object value) => JsonSerializer.Serialize(value, BundleZip.Json);
}
