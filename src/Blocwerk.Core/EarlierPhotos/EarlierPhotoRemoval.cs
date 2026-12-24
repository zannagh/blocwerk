// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.EarlierPhotos;

/// <summary>What a removal could not reach.</summary>
/// <param name="ScanOriginalStays">
/// The photo came with an iPhone scan, and the scan's records do not say for sure which of its uploads it is: that upload is
/// still in the scan's folder, until the scan's files are deleted. Null when the photo was removed before: only that removal knew.
/// </param>
public sealed record EarlierPhotoRemoval(bool? ScanOriginalStays);
