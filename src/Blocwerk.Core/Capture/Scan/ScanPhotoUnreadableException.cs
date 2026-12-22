// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan;

/// <summary>A scan's photo whose place cannot be erased, so the scan's files must not leave the server.</summary>
/// <param name="number">The photo's number in the scan, from 1, in the manifest's order.</param>
/// <param name="name">Its package name.</param>
public sealed class ScanPhotoUnreadableException(int number, string name) : Exception(
    $"Photo {number} of the scan ({name.Split('/')[^1]}) cannot be read, so the place it was taken at cannot be removed and the "
    + "scan was not sent to a 3D runner. Take that photo again and upload the scan with the new one.");
