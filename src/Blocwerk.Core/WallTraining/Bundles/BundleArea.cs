// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>A marked region in a bundle, in pixels of image.jpg.</summary>
/// <param name="Id">The area's id.</param>
/// <param name="Kind">Volume, Ignore or Checked.</param>
/// <param name="Reason">For an ignored area: why.</param>
/// <param name="Outline">The ring.</param>
/// <param name="NeedsCheck">A checked area edited since it was checked; it does not count.</param>
/// <param name="ProposalId">The proposed hold it came from (a volume the detector found), or null.</param>
public sealed record BundleArea(Guid Id, string Kind, string? Reason, double[][] Outline, bool NeedsCheck, Guid? ProposalId);
