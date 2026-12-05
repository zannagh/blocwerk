// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>One file's SHA-256 (hex) and size in a bundle's manifest.json.</summary>
public sealed record BundleManifestEntry(string Sha256, long Size);
