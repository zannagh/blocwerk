// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Every image the app serves has a content hash column: each <c>byte[]</c> in the model is a stamped blob
/// (<see cref="ContentHashColumn.InDatabase"/>), a hash itself, or deliberately unhashed below with a reason; and each
/// stored-file column of an asset row is hashed by its writer or deliberately unhashed. A new image column or stored-file
/// column fails here until it is placed. That saving bytes leaves the hash non-null is
/// <see cref="ContentHashStampTests.EveryStampedColumn_IsHashedOnInsert"/> and the writer tests.
/// </summary>
public class ContentHashGuardTests
{
    /// <summary>Blobs that are never served on the hashed asset path, with why.</summary>
    private static readonly Dictionary<(Type, string), string> UnhashedBlobs = new()
    {
        [(typeof(BetaVideo), nameof(BetaVideo.Data))] = "legacy in-database clip bytes; video bytes stay network-only",
        [(typeof(JournalBlob), nameof(JournalBlob.Bytes))] = "change-journal storage, keyed by its own Sha256, never served",
        [(typeof(WallScanZoom), nameof(WallScanZoom.PhotoSha256))] = "a copy of the panel photo's hash, naming the photo the tiles fit; no bytes of its own",
        [(typeof(WallRemovedPhoto), nameof(WallRemovedPhoto.PhotoSha256))] = "the hash of a photo that is gone; no bytes of its own",
        [(typeof(HoldProductModel), nameof(HoldProductModel.Sha256))] = "the hash of the shape's file, stamped by its writer",
        [(typeof(HoldGripPaint), nameof(HoldGripPaint.Sha256))] = "the hash of the paint's bytes, its key",
        [(typeof(HoldGripPaint), nameof(HoldGripPaint.Data))] = "a surface's painted points, named by their own hash in a shape's grips",
        [(typeof(HoldScan), nameof(HoldScan.Sha256))] = "the hash of the scan's package file, checked and stamped by its store; only its owner gets the file",
        [(typeof(HoldScan), nameof(HoldScan.ModelSha256))] = "the hash of the scan's model file, checked and stamped by its store; only its owner gets the file",
        [(typeof(HoldScan), nameof(HoldScan.PreviewSha256))] = "the hash of the scan's preview file, checked and stamped by its store; only its owner gets the file",
        [(typeof(GymPlanPicture), nameof(GymPlanPicture.Content))] = "a picture the gym's people trace; nothing serves it yet",
    };

    /// <summary>Stored-file columns of asset rows and the column holding each file's hash (the backfill's list too).</summary>
    private static readonly Dictionary<(Type, string), string> HashedFiles =
        ContentHashFileColumn.Stored.ToDictionary(c => (c.Entity, c.Path), c => c.Hash);

    /// <summary>Stored-file columns that are never served on the hashed asset path, with why.</summary>
    private static readonly Dictionary<(Type, string), string> UnhashedFiles = new()
    {
        [(typeof(BetaVideo), nameof(BetaVideo.StoragePath))] = "video bytes and HLS stay network-only",
        [(typeof(WallGeometrySplat), nameof(WallGeometrySplat.UncleanedStoredPath))] = "kept to revert the floater clean-up; not viewed",
        [(typeof(WallGeometryTexture), nameof(WallGeometryTexture.SourceMapStoredPath))] = "working data; hashed as a §6.5 document if at all",
        [(typeof(WallCapturePhoto), nameof(WallCapturePhoto.StoredPath))] = "capture input (close-ups stay network-only)",
        [(typeof(WallCapture), nameof(WallCapture.VideoStoredPath))] = "capture input",
        [(typeof(WallCapture), nameof(WallCapture.SparsePointsStoredPath))] = "capture working data",
        [(typeof(CaptureDetectionRecord), nameof(CaptureDetectionRecord.StoredPath))] = "detector record, not an asset",
    };

    [Fact]
    public void EveryBlob_IsStamped_OrAHash_OrDeliberatelyUnhashed()
    {
        using var h = new WallTestHarness();
        using var db = h.CreateContext();
        var stamped = ContentHashColumn.InDatabase.ToDictionary(c => (c.Entity, c.Bytes), c => c.Hash);
        var hashes = ContentHashColumn.InDatabase.Select(c => (c.Entity, c.Hash))
            .Concat(HashedFiles.Select(f => (f.Key.Item1, f.Value)))
            .ToHashSet();

        var unplaced = db.Model.GetEntityTypes()
            .SelectMany(e => e.GetProperties().Where(p => p.ClrType == typeof(byte[])).Select(p => (e.ClrType, p.Name)))
            .Where(p => !stamped.ContainsKey(p) && !hashes.Contains(p) && !UnhashedBlobs.ContainsKey(p))
            .Select(p => $"{p.ClrType.Name}.{p.Name}")
            .ToList();

        Assert.True(unplaced.Count == 0, $"Give these a hash column in ContentHashColumn.InDatabase, or list them as unhashed: {string.Join(", ", unplaced)}");
        foreach (var (entity, hash) in hashes)
        {
            Assert.Equal(typeof(byte[]), db.Model.FindEntityType(entity)?.FindProperty(hash)?.ClrType);
        }
    }

    [Fact]
    public void EveryStoredFileColumn_IsHashed_OrDeliberatelyUnhashed()
    {
        using var h = new WallTestHarness();
        using var db = h.CreateContext();
        var unplaced = db.Model.GetEntityTypes()
            .SelectMany(e => e.GetProperties()
                .Where(p => p.ClrType == typeof(string) && (p.Name.EndsWith("StoredPath", StringComparison.Ordinal) || p.Name == "StoragePath"))
                .Select(p => (e.ClrType, p.Name)))
            .Where(p => !HashedFiles.ContainsKey(p) && !UnhashedFiles.ContainsKey(p))
            .Select(p => $"{p.ClrType.Name}.{p.Name}")
            .ToList();

        Assert.True(unplaced.Count == 0, $"Hash these files in their writer (and list them here), or list them as unhashed: {string.Join(", ", unplaced)}");
    }
}
