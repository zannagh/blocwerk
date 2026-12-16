// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Runners;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>What starting a scan's processing answers.</summary>
/// <param name="JobId">The job queued, or the job whose kept result is imported again.</param>
/// <param name="Runner">
/// Whether a scan computer can take the queued job now; null when nothing was queued (a kept result is imported again) or
/// the lookup failed. A notice only.
/// </param>
public sealed record ScanStartOutcome(Guid JobId, ScanRunnerAvailability? Runner);
