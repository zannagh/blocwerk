// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>A split given at an earlier download, with the photo's hashes.</summary>
public sealed record StoredSplit(Guid ProjectId, string Split, string Group, long SimilarityHash, long MirrorSimilarityHash);
