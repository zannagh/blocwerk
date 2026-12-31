// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data;
using System.Security.Cryptography;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining.Walls;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.WallTraining.Bundles;

public sealed partial class TrainingBundleService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    TrainingGate gate,
    TrainingQuota quota,
    TrainingFileStore store,
    TrainingUploadSlots slots,
    TrainingConfirmLimit confirms,
    ILogger<TrainingBundleService> logger,
    TimeProvider? time = null) : ITrainingBundleService
{
    /// <summary>The most versions one photo ever has.</summary>
    public const int MaxVersions = 20;

    private const string EmptyProposal = "{\"holds\":[]}";
    private readonly TimeProvider clock = time ?? TimeProvider.System;

    public Task<TrainingConfirmCheck?> CheckAsync(Guid projectId, CancellationToken ct = default) => CheckDraftAsync(projectId, null, ct);

    public Task<TrainingConfirmCheck?> CheckAsync(Guid projectId, bool wholeImageChecked, CancellationToken ct = default) =>
        CheckDraftAsync(projectId, wholeImageChecked, ct);

    private async Task<TrainingConfirmCheck?> CheckDraftAsync(Guid projectId, bool? wholeImageChecked, CancellationToken ct) =>
        (await MeasureAsync(projectId, wholeImageChecked, ct)).Check;

    // What a confirm would say now, and how many bytes more it would store.
    private async Task<(TrainingConfirmCheck? Check, long More)> MeasureAsync(Guid projectId, bool? wholeImageChecked, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var owner = await gate.EnabledOwnerAsync(db, ct);
        var project = await db.TrainingProjects.AsNoTracking().OwnedBy(owner).FirstOrDefaultAsync(p => p.Id == projectId, ct);
        if (project is null || project.State != TrainingProjectState.Draft || await store.Files.ReadAsync(project.ImageFile, ct) is not { } image)
        {
            return (null, 0);
        }

        if (wholeImageChecked is { } whole)
        {
            // The row was read without tracking: this never reaches the database.
            project.DraftJson = (TrainingLabels.Parse(project.DraftJson) with { WholeImageChecked = whole }).ToJson();
        }

        // The size of what would be stored now, so that nobody answers every question first and is refused then. Painting
        // the people out decodes the whole photo, so it takes a turn like an upload's decoding.
        using var turn = await slots.EnterIntakeAsync(ct);
        var (document, bundleImage, check) = TrainingBundleBuilder.Build(project, image, Guid.Empty, 0, null, clock.GetUtcNow());
        var zip = BundleZip.Write(document, bundleImage, project.ProposalJson ?? EmptyProposal);
        var more = zip.LongLength - (await ReplacedAsync(db, owner, projectId, ct)).Sum(b => b.SizeBytes);
        return await RefusalAsync(db, owner, projectId, zip.LongLength, ct) is { } noRoom
            ? (check with { Blocks = [.. check.Blocks, noRoom], NoRoom = noRoom }, more)
            : (check, more);
    }

    public async Task<int> ConfirmAsync(Guid projectId, int stamp, CancellationToken ct = default)
    {
        var more = gate.IsGuest ? await AdmitVisitorAsync(projectId, ct) : 0;
        using var turn = await slots.EnterIntakeAsync(ct);
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var owner = await gate.OwnerAsync(db, ct);

        // Again now that the turn is held: others may have stored theirs while this one waited.
        if (more > 0 && await quota.TotalRefusalAsync(db, owner, more, ct) is { } since)
        {
            throw new TrainingRefusedException(since);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await gate.EnsureEnabledAsync(db, owner, ct);
        var project = await db.TrainingProjects.OwnedBy(owner).FirstOrDefaultAsync(p => p.Id == projectId, ct)
            ?? throw new TrainingRefusedException("There is no such training photo.");
        await EnsureConfirmableAsync(db, project, stamp, ct);
        var image = await store.Files.ReadAsync(project.ImageFile, ct) ?? throw new TrainingRefusedException("The photo is missing.");
        var previous = await db.TrainingBundles.Where(b => b.ProjectId == projectId).MaxAsync(b => (int?)b.Version, ct);
        if (previous >= MaxVersions)
        {
            throw new TrainingRefusedException(
                $"This photo was sent {MaxVersions} times, the most allowed. The last version stays; delete the photo to start again.");
        }

        var bundle = new TrainingBundle { ProjectId = projectId, Version = (previous ?? 0) + 1, ConfirmedAt = clock.GetUtcNow() };
        var (document, bundleImage, check) = TrainingBundleBuilder.Build(project, image, bundle.Id, bundle.Version, previous, bundle.ConfirmedAt);
        if (!check.CanConfirm)
        {
            throw new TrainingRefusedException(check.Blocks[0]);
        }

        var zip = BundleZip.Write(document, bundleImage, project.ProposalJson ?? EmptyProposal);
        var replaced = await ReplacedAsync(db, owner, projectId, ct);
        if (await quota.SendRefusalAsync(db, owner, zip.LongLength, ct, replaced.Sum(b => b.SizeBytes)) is { } noRoom)
        {
            throw new TrainingRefusedException(noRoom);
        }

        var old = Replace(project, replaced);
        await StoreVersionAsync(db, transaction, project, bundle, zip, ct);
        store.TryDelete(old);
        logger.LogInformation("Training project {ProjectId}: version {Version} confirmed.", projectId, bundle.Version);
        return bundle.Version;
    }

    // The zip first, then its row in the caller's transaction; the file goes again when the row cannot be written.
    private async Task StoreVersionAsync(
        BlocwerkDbContext db,
        IDbContextTransaction transaction,
        TrainingProject project,
        TrainingBundle bundle,
        byte[] zip,
        CancellationToken ct)
    {
        bundle.File = await store.Files.SaveAsync(zip, ".zip", ct);
        try
        {
            bundle.Hash = Convert.ToHexStringLower(SHA256.HashData(zip));
            bundle.SizeBytes = zip.LongLength;
            bundle.Format = BundleDocument.FormatName;
            bundle.Source = project.Source.ToString();
            bundle.RightsDetail = project.RightsDetail;
            bundle.LicenceName = project.LicenceName;
            bundle.LicenceText = project.LicenceText;
            bundle.AuthorCredit = project.AuthorCredit;
            db.TrainingBundles.Add(bundle);
            project.State = TrainingProjectState.Confirmed;
            project.EditStamp++;
            project.StoredBytes += zip.LongLength;
            project.UpdatedAt = bundle.ConfirmedAt;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch
        {
            store.TryDelete([bundle.File]);
            throw;
        }
    }

    public async Task<bool> EditAgainAsync(Guid projectId, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var owner = await gate.EnabledOwnerAsync(db, ct);
        var now = clock.GetUtcNow();
        var changed = await db.TrainingProjects
            .OwnedBy(owner)
            .Where(p => p.Id == projectId && p.State == TrainingProjectState.Confirmed)
            .ExecuteUpdateAsync(
                s => s.SetProperty(p => p.State, TrainingProjectState.Draft).SetProperty(p => p.EditStamp, p => p.EditStamp + 1).SetProperty(p => p.UpdatedAt, now),
                ct);
        return changed == 1;
    }

    public async Task<IReadOnlyList<TrainingBundleItem>> VersionsAsync(Guid projectId, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var owner = await gate.OwnerAsync(db, ct);
        var mine = db.TrainingProjects.OwnedBy(owner);
        var rows = await db.TrainingBundles.AsNoTracking()
            .Where(b => b.ProjectId == projectId && mine.Any(p => p.Id == b.ProjectId))
            .Select(b => new TrainingBundleItem(b.Id, b.Version, b.ConfirmedAt, b.ApprovedAt != null, b.RejectedAt != null, b.WithdrawnAt != null, b.RejectionReason))
            .ToListAsync(ct);
        return [.. rows.OrderBy(b => b.Version)];
    }

    private static async Task EnsureConfirmableAsync(BlocwerkDbContext db, TrainingProject project, int stamp, CancellationToken ct)
    {
        if (project.State != TrainingProjectState.Draft)
        {
            throw new TrainingRefusedException("Only a draft can be confirmed.");
        }

        if (project.DetectionState is TrainingDetectionState.Pending or TrainingDetectionState.Running)
        {
            throw new TrainingRefusedException("Wait until the holds are detected.");
        }

        if (project.EditStamp != stamp)
        {
            throw new TrainingRefusedException("The labels were saved meanwhile from another page. Load the newest labels first.");
        }

        if (!await TrainingWallConsents.AllowsAsync(db, project, ct))
        {
            throw new TrainingRefusedException(TrainingWallPhotoService.SwitchedOff);
        }
    }
}
