// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Assets.Resolution;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.HoldProducts.Grips;
using Blocwerk.Core.Services.HoldProducts.Shapes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>A wall's 3D shapes: the picture's rights, and it shows at once on that wall while it waits in the queue.</summary>
public sealed partial class WallHoldProductService
{
    public async Task<HoldProductView> SetModelAsync(Guid wallId, Guid productId, Guid? setMember, byte[] glb, CancellationToken ct = default)
    {
        var (db, userId) = await EditorContextAsync(wallId);
        await using var context = db;
        var id = (await ProductAsync(db, userId, productId)).Id;

        // Only now, for somebody who may: the file is taken apart before anything is locked or written.
        if (!Files.Uploads.TryCount(userId, Files.Limits.UploadsPerHour))
        {
            throw new HoldModelBusyException("That is a lot of 3D shapes for one hour. Try again later.");
        }

        if (Files.FreeBytes() - glb.Length < Files.Limits.MinFreeDiskBytes)
        {
            throw new HoldModelFullException("The site is short of space at the moment. Try again later, or tell an administrator.");
        }

        var stored = await GlbRewriteGate.Shared.RewriteAsync(glb, ct);
        var model = new HoldProductModel
        {
            ProductId = id, SetMemberId = setMember ?? Guid.Empty, WallId = wallId, ChangedByUserId = userId,
            Sha256 = SHA256.HashData(stored), Bytes = stored.Length, InQueue = true,
            FileName = await Files.SaveAsync(stored),
        };
        try
        {
            var compared = await ShapeComparison.OfAsync(db, wallId, id, model.SetMemberId, stored, model.Sha256, ct);
            await WriteModelAsync(db, id, wallId, () => PutAsync(db, model, compared, ct));
        }
        finally
        {
            // Not written, or the same as everybody's: then no row names the file.
            if (!await db.HoldProductModels.AnyAsync(m => m.FileName == model.FileName))
            {
                Files.Delete([model.FileName]);
            }
        }

        logger.LogInformation("Shape of hold product {ProductId} linked for wall {WallId} by {UserId}", id, wallId, userId);
        return (await HoldProductQueries.ViewAsync(db, id, HoldProductViewer.Public, wallId: wallId))!;
    }

    public async Task<HoldProductView> RemoveModelAsync(Guid wallId, Guid productId, Guid? setMember, string? expectedSha = null)
    {
        var (db, userId) = await EditorContextAsync(wallId);
        await using var context = db;
        var id = (await ProductAsync(db, userId, productId)).Id;
        var key = setMember ?? Guid.Empty;

        // A merged product's address: the product it became may have been sent a shape the caller never saw.
        if (id != productId && expectedSha is null)
        {
            throw new WallProductChangedException();
        }

        await WriteModelAsync(db, id, wallId, async () =>
        {
            var own = await db.HoldProductModels.FirstOrDefaultAsync(m => m.WallId == wallId && m.ProductId == id && m.SetMemberId == key);
            if (expectedSha is not null
                && !string.Equals(own is null ? null : HoldProductQueries.Hex(own.Sha256), expectedSha, StringComparison.OrdinalIgnoreCase))
            {
                throw new WallProductChangedException();
            }

            if (own is null)
            {
                return false;
            }

            db.HoldProductModels.Remove(own);
            await db.SaveChangesAsync();
            return true;
        });
        logger.LogInformation("Shape of hold product {ProductId} unlinked from wall {WallId} by {UserId}", id, wallId, userId);
        return (await HoldProductQueries.ViewAsync(db, id, HoldProductViewer.Public, wallId: wallId))!;
    }

    public async Task<HoldModelFile?> ModelAsync(Guid wallId, Guid productId, string sha, string? shareToken)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        var queuedOnly = await AccessAsync(db, wallId, shareToken) == AssetAccess.None;
        if ((queuedOnly && !await IsAppAdminAsync(db))
            || await HoldProductQueries.ResolveAsync(db, productId) is not { } id)
        {
            return null;
        }

        var sharedShown = !queuedOnly && (await HoldModelViews.SharedShownAsync(db, wallId, [id], CancellationToken.None)).Count > 0;
        var rows = await db.HoldProductModels.AsNoTracking()
            .Where(m => m.ProductId == id && (m.WallId == wallId || (m.WallId == null && sharedShown)) && (!queuedOnly || m.InQueue))
            .ToListAsync();
        var row = rows.FirstOrDefault(m => string.Equals(HoldProductQueries.Hex(m.Sha256), sha, StringComparison.OrdinalIgnoreCase));
        return row is not null && Files.PathOf(row.FileName) is { } path ? new HoldModelFile(path, row.Sha256, row.Bytes) : null;
    }

    private HoldModelFiles Files => modelFiles ?? throw new InvalidOperationException("No store for 3D shapes is set up.");

    // Under the product's lock, with the wall's resync; the files rows no longer name go once it committed.
    private Task<bool> WriteModelAsync(BlocwerkDbContext db, Guid productId, Guid wallId, Func<Task<bool>> write) =>
        HoldModelUpkeep.ForgettingAsync(db, Files, [productId], () =>
            HoldProductRaces.RetryableAsync(() => HoldProductFeed.RunAsync(db, async () =>
            {
                await HoldProductLocks.ProductsAsync(db, [productId]);
                var changed = await write();
                return (changed, (IReadOnlyCollection<Guid>)(changed ? [wallId] : []));
            }, logger)));

    // The wall's one shape for this hold of the set: replaced, or dropped when what came is everybody's own.
    private async Task<bool> PutAsync(BlocwerkDbContext db, HoldProductModel model, ShapeComparison? compared, CancellationToken ct)
    {
        var shared = await LockedProductAsync(db, model.ProductId);
        var version = await db.WallHoldProducts.AsNoTracking()
            .FirstOrDefaultAsync(o => o.WallId == model.WallId && o.ProductId == model.ProductId);
        var set = version?.Changed.HasFlag(WallProductFields.SetMembers) == true ? version.SetMembers : shared.SetMembers;
        if (model.SetMemberId == Guid.Empty && set is { Count: > 0 })
        {
            throw new HoldModelMemberMissingException();
        }

        if (!HoldModelViews.Keys(set).Contains(model.SetMemberId))
        {
            // The set is not what the sender saw: which hold this is can't be told.
            throw new WallProductChangedException();
        }

        var rows = await db.HoldProductModels
            .Where(m => m.ProductId == model.ProductId && m.SetMemberId == model.SetMemberId && (m.WallId == model.WallId || m.WallId == null))
            .ToListAsync();
        var own = rows.FirstOrDefault(m => m.WallId is not null);
        var everybodys = rows.FirstOrDefault(m => m.WallId is null);
        var shown = (await HoldModelViews.SharedShownAsync(db, model.WallId!.Value, [model.ProductId], ct)).Count > 0;
        await ShapeInheritance.ApplyAsync(db, model, own, shown ? everybodys : null, compared, ct);
        if (everybodys is not null && everybodys.Sha256.AsSpan().SequenceEqual(model.Sha256)
            && (!shown || GripJson.Same(everybodys.Grips, model.Grips)))
        {
            if (own is not null)
            {
                db.HoldProductModels.Remove(own);
            }
        }
        else if (own is null)
        {
            await HoldModelRoom.EnsureAsync(db, Files.Limits, model, null);
            db.HoldProductModels.Add(model);
        }
        else
        {
            await HoldModelRoom.EnsureAsync(db, Files.Limits, model, own);
            (own.FileName, own.Sha256, own.Bytes) = (model.FileName, model.Sha256, model.Bytes);
            (own.FrameId, own.Grips) = (model.FrameId, model.Grips);
            (own.ChangedByUserId, own.UpdatedAt, own.InQueue) = (model.ChangedByUserId, model.UpdatedAt, true);
            own.Version++;
        }

        await db.SaveChangesAsync();
        return true;
    }
}
