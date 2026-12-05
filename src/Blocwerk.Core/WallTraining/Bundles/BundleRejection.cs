// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>A proposed hold the person deleted: that spot is a known wrong detection.</summary>
/// <param name="ProposalId">The proposed hold.</param>
/// <param name="Box">Its box in pixels of image.jpg.</param>
public sealed record BundleRejection(Guid ProposalId, double[] Box);
