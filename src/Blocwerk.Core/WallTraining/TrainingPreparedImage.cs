// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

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
    double Sharpness);
