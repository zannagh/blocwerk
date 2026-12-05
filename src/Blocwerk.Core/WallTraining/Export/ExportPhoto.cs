// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>A photo whose newest approved version goes into a download.</summary>
public sealed record ExportPhoto(
    Guid ProjectId,
    Guid BundleId,
    int Version,
    string File,
    string Hash,
    long SimilarityHash,
    long MirrorSimilarityHash,
    double Sharpness);
