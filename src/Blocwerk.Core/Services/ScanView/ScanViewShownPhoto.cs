// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.ScanView;

/// <summary>A live panel's photo and, when it is a crop, the kept original it was cut from.</summary>
/// <param name="PanelId">The panel.</param>
/// <param name="Sha">The hash of the photo it shows.</param>
/// <param name="OriginalSha">The hash of the uncropped original; null when the photo is not cropped (or not yet hashed).</param>
/// <param name="Crop">The crop as shares of the original, <c>[left, top, width, height]</c>; null when not cropped.</param>
internal sealed record ScanViewShownPhoto(Guid PanelId, byte[] Sha, byte[]? OriginalSha, double[]? Crop);
