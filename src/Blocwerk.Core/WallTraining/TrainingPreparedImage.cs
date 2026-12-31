// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.WallTraining;

/// <summary>An uploaded photo made ready to store: upright, without metadata, with the copy the editor shows.</summary>
public sealed record TrainingPreparedImage(
    byte[] Image,
    byte[] Preview,
    int Width,
    int Height,
    string Hash,
    long SimilarityHash,
    long MirrorSimilarityHash,
    double Sharpness)
{
    /// <summary>A new draft of this photo, once its two files are stored.</summary>
    public TrainingProject ToProject(TrainingOwner owner, string title, string imageFile, string previewFile, DateTimeOffset now) => new()
    {
        OwnerUserId = owner.UserId,
        OwnerGuestId = owner.GuestId,
        Title = title,
        ImageFile = imageFile,
        PreviewFile = previewFile,
        ImageHash = Hash,
        ImageWidth = Width,
        ImageHeight = Height,
        StoredBytes = Image.LongLength + Preview.LongLength,
        SimilarityHash = SimilarityHash,
        MirrorSimilarityHash = MirrorSimilarityHash,
        Sharpness = Sharpness,
        CreatedAt = now,
        UpdatedAt = now,
    };
}
