// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>Why a wall that its first scan made cannot start again right now, in sentences for the wall's admins.</summary>
public static class StartAgainStops
{
    public const string Boulder = "Starting again is not possible: somebody has set a boulder on this wall. Drafts and archived boulders count too.";

    public const string OpenUpdate = "An update or a scan of this wall is still open. Finish or discard it first.";

    public const string UnconfirmedPhoto = "A new photo of this wall is still waiting to be confirmed. Confirm or discard it first.";

    public const string Capture = "A 3D capture of this wall is still being processed. Try again once it is done.";

    public const string PhotoChanged = "Starting again is not possible: a photo of this wall was changed after the scan, and it would be deleted.";

    public const string NotRecorded = "Starting again is not possible: it was not recorded what the scan brought onto this wall.";

    public static string PhotosAdded(int count) => count == 1
        ? "Starting again is not possible: a photo was added after the scan, and it would be deleted."
        : $"Starting again is not possible: {count} photos were added after the scan, and they would be deleted.";

    public static string HoldsAdded(int count) => count == 1
        ? "Starting again is not possible: a hold was added after the scan, and it would be deleted. If nobody needs it, delete it first."
        : $"Starting again is not possible: {count} holds were added after the scan, and they would be deleted. If nobody needs them, delete them first.";
}
