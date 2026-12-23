// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan.Processing;

namespace Blocwerk.Web.Controllers;

/// <summary>Whether the wall can be emptied and started again.</summary>
/// <param name="Offer">What it would take back, or why it is not possible now; null when it is not offered at all.</param>
public sealed record StartAgainResponse(ScanStartAgain? Offer);
