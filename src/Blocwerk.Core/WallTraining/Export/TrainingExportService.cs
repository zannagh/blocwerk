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

    public async Task<TrainingExportSummary> WriteAsync(Stream output, DateTimeOffset? since, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var admin = await gate.AdminAsync(db, ct);
        var until = clock.GetUtcNow();
        var photos = await PhotosAsync(db, since, until, ct);
        var withdrawn = await WithdrawnAsync(db, since, until, ct);
        var stored = await db.TrainingSplits.AsNoTracking()
            .Where(s => photos.Select(p => p.ProjectId).Contains(s.ProjectId))
            .ToDictionaryAsync(s => s.ProjectId, s => s.Split, ct);
        var plan = TrainingSplitPlanner.Plan(photos, stored);
        var report = new ExportReport(since, until);

        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            var coco = new Dictionary<string, CocoWriter>();
            var credits = new StringBuilder();
            foreach (var photo in photos)
            {
                await WritePhotoAsync(zip, photo, plan, coco, credits, report, ct);
            }

            foreach (var (split, writer) in coco)
            {
                await AddAsync(zip, $"coco/{split}.json", writer.Write(), ct);
            }

            await AddAsync(zip, "data.yaml", YoloLabels.DataYaml(), ct);
            await AddAsync(zip, "credits.txt", credits.ToString(), ct);
            await AddAsync(zip, "split.json", Json(photos.Where(p => report.Exported.Contains(p.BundleId)).Select(p => new { bundle = p.BundleId, project = p.ProjectId, group = plan.Groups[p.ProjectId], split = plan.Splits[p.ProjectId] })), ct);
            await AddAsync(zip, "withdrawn.json", Json(withdrawn), ct);
            await AddAsync(zip, "report.json", Json(report.Finish(plan.MergedGroups, withdrawn.Count)), ct);
        }

        await RecordAsync(db, admin.Id, since, until, report, withdrawn.Count, photos, plan, stored, ct);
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
        ZipArchive zip, ExportPhoto photo, TrainingSplitPlan plan, Dictionary<string, CocoWriter> coco, StringBuilder credits, ExportReport report, CancellationToken ct)
    {
        if (photo.Sharpness < settings.Training.ExportMinSharpness)
        {
            report.Blurry.Add(photo.BundleId);
            return;
        }

        if (await store.Files.ReadAsync(photo.File, ct) is not { } bundleZip)
        {
            report.Missing.Add(photo.BundleId);
            return;
        }

        var files = BundleZip.Read(bundleZip);
        var bundle = JsonSerializer.Deserialize<BundleDocument>(files[BundleZip.BundleEntry], BundleZip.Json)!;
        var frame = ExportFramer.Frame(bundle, files[BundleZip.ImageEntry]);
        var split = plan.Splits[photo.ProjectId];
        await AddAsync(zip, $"bundles/{photo.BundleId}.zip", bundleZip, ct);
        await AddAsync(zip, $"images/{split}/{photo.BundleId}.jpg", frame.Image, ct);
        await AddAsync(zip, $"labels/{split}/{photo.BundleId}.txt", YoloLabels.Write(frame), ct);
        (coco.TryGetValue(split, out var writer) ? writer : coco[split] = new CocoWriter()).Add($"images/{split}/{photo.BundleId}.jpg", frame);
        if (bundle.Rights.AuthorCredit is { } credit)
        {
            credits.Append($"{photo.BundleId}: {credit} ({bundle.Rights.LicenceName})\n");
        }

        report.Add(photo.BundleId, split, frame);
    }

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
