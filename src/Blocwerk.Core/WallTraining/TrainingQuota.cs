// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// The limits per user (stored bytes and number of projects) and for all users together (stored bytes). Everything
/// stored counts, not a time window.
/// </summary>
public sealed class TrainingQuota(BlocwerkSettings settings)
{
    public const string TotalFull =
        "Wall Training takes no new photos at the moment. Your photos are safe, and you can go on with them.";

    public const string GuestTotalFull =
        "Wall Training takes no new photos from visitors without an account at the moment. Sign in to send yours.";

    public async Task<TrainingUsage> UsageAsync(BlocwerkDbContext db, TrainingOwner owner, CancellationToken ct)
    {
        var sizes = await db.TrainingProjects.AsNoTracking()
            .OwnedBy(owner)
            .Where(p => p.State != Enums.TrainingProjectState.Withdrawn)
            .Select(p => p.StoredBytes)
            .ToListAsync(ct);
        var limits = settings.Training;
        return new TrainingUsage(
            sizes.Count,
            sizes.Sum(),
            owner.IsGuest ? limits.MaxProjectsPerGuest : limits.MaxProjectsPerUser,
            owner.IsGuest ? Math.Min(limits.QuotaBytes, TrainingSettings.GuestQuotaBytes) : limits.QuotaBytes);
    }

    /// <summary>Throws when one more project of <paramref name="incomingBytes"/> does not fit.</summary>
    public async Task EnsureRoomAsync(BlocwerkDbContext db, TrainingOwner owner, long incomingBytes, CancellationToken ct)
    {
        var usage = await UsageAsync(db, owner, ct);
        if (usage.Projects >= usage.MaxProjects)
        {
            throw new TrainingRefusedException($"You have {usage.Projects} training projects, the most allowed. Delete one first.");
        }

        if (usage.Bytes + Math.Max(0, incomingBytes) > usage.MaxBytes)
        {
            throw new TrainingRefusedException(
                $"Your training photos would take more than {TrainingUsage.Megabytes(usage.MaxBytes)} MB. Delete a project first.");
        }
    }

    /// <summary>
    /// Why a version of <paramref name="incomingBytes"/> does not fit into the user's bytes, or null. The number of projects
    /// does not matter here: the photo is one of them already.
    /// </summary>
    public async Task<string?> SendRefusalAsync(
        BlocwerkDbContext db, TrainingOwner owner, long incomingBytes, CancellationToken ct, long replacedBytes = 0)
    {
        var usage = await UsageAsync(db, owner, ct);
        return usage.Bytes - replacedBytes + incomingBytes <= usage.MaxBytes
            ? null
            : $"With this photo sent, your training photos would take more than {TrainingUsage.Megabytes(usage.MaxBytes)} MB. "
                + "Your labels are saved. Delete a photo you no longer need, then send this one.";
    }

    public async Task<TrainingTotal> TotalAsync(BlocwerkDbContext db, CancellationToken ct)
    {
        var stored = db.TrainingProjects.Where(p => p.State != Enums.TrainingProjectState.Withdrawn);
        var shapes = await db.HoldProductModels.IgnoreQueryFilters().SumAsync(m => (long)m.Bytes, ct);
        return new TrainingTotal(
            await stored.CountAsync(ct),
            await stored.SumAsync(p => p.StoredBytes, ct),
            settings.Training.TotalQuotaBytes,
            await stored.Where(p => p.OwnerGuestId != null).SumAsync(p => p.StoredBytes, ct),
            settings.Training.GuestTotalQuotaBytes)
        {
            ShapeBytes = shapes,
            ShapeMaxBytes = shapes > 0 ? settings.HoldModels.MaxTotalBytes : 0,
        };
    }

    /// <summary>
    /// Why <paramref name="incomingBytes"/> more do not fit into what all users may store together, or, for a visitor,
    /// into what all visitors may; null when they fit.
    /// </summary>
    public async Task<string?> TotalRefusalAsync(BlocwerkDbContext db, TrainingOwner owner, long incomingBytes, CancellationToken ct)
    {
        var total = await TotalAsync(db, ct);
        if (!total.HasRoomFor(incomingBytes))
        {
            return TotalFull;
        }

        return owner.IsGuest && !total.HasGuestRoomFor(incomingBytes) ? GuestTotalFull : null;
    }

    /// <summary>
    /// Throws when a new photo of <paramref name="incomingBytes"/> does not fit, see <see cref="TotalRefusalAsync"/>.
    /// Ask before a serializable transaction, not in it: reading everybody's rows there makes uploads of different users
    /// fail each other. So photos arriving at the same moment can pass the total by their own size.
    /// </summary>
    public async Task EnsureTotalRoomAsync(BlocwerkDbContext db, TrainingOwner owner, long incomingBytes, CancellationToken ct)
    {
        if (await TotalRefusalAsync(db, owner, incomingBytes, ct) is { } full)
        {
            throw new TrainingRefusedException(full);
        }
    }
}
