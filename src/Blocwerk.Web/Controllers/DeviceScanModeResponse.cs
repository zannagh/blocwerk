// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;

namespace Blocwerk.Web.Controllers;

/// <summary>The former "3D scan updates" setting and the wall's scans, for the released companion app (0.2).</summary>
/// <param name="Mode">Always Scan: every wall takes scans.</param>
/// <param name="CanSwitchToPanels">Always true: nothing ties a wall to scans.</param>
/// <param name="Scans">The wall's ten most recent scans, newest first.</param>
/// <param name="MayDeleteScans">True when the caller may remove a received scan (an administrator of the installation).</param>
public sealed record DeviceScanModeResponse(string Mode, bool CanSwitchToPanels, IReadOnlyList<WallScanSummary> Scans, bool MayDeleteScans);
