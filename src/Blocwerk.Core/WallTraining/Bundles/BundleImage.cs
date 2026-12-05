// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>Facts about the bundle's image.jpg.</summary>
/// <param name="Width">Pixels.</param>
/// <param name="Height">Pixels.</param>
/// <param name="Sha256">Of image.jpg, hex.</param>
/// <param name="SimilarityHash">64-bit perceptual hash of the photo, hex.</param>
/// <param name="MirrorSimilarityHash">The same of its mirror image, hex.</param>
/// <param name="Sharpness">The blur measure taken at upload; higher is sharper.</param>
/// <param name="PeoplePainted">How many areas marked as a person were painted grey.</param>
public sealed record BundleImage(int Width, int Height, string Sha256, string SimilarityHash, string MirrorSimilarityHash, double Sharpness, int PeoplePainted);
