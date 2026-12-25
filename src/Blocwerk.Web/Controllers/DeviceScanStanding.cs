// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The wall page's line about a 3D scan.</summary>
/// <param name="ScanId">The scan.</param>
/// <param name="Step">The name of its <see cref="Core.Capture.Scan.Progress.ScanProgressStep"/>.</param>
/// <param name="Text">The page's sentence.</param>
/// <param name="Busy">Something works on the scan, or will as soon as a computer is free.</param>
/// <param name="Alert">The scan stopped by itself.</param>
/// <param name="CanStart">The caller may start it, or start it again.</param>
/// <param name="Start">The start button's word when <paramref name="CanStart"/>, else null.</param>
/// <param name="ScanAgain">Another try cannot help; the caller, an admin, can record or upload another scan.</param>
/// <param name="CheckModel">A 3D model waits for the caller, an admin, to check it.</param>
/// <param name="OpenUpdate">The update failed; the caller, an admin, can open it.</param>
/// <param name="ReviewWaits">The found holds wait for the caller, an admin, to check them.</param>
public sealed record DeviceScanStanding(
    Guid ScanId, string Step, string Text, bool Busy, bool Alert, bool CanStart, string? Start, bool ScanAgain, bool CheckModel, bool OpenUpdate, bool ReviewWaits);
