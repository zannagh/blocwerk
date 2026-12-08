// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>A hold batch that stopped at a failed step.</summary>
/// <param name="Message">Why it stopped (the refusal, or a generic message for an unexpected failure).</param>
/// <param name="Saved">What was saved before it stopped; it stays saved.</param>
/// <param name="Current">
/// On a 409 for stale holds (<c>saved.stale</c>): their current state, with the revision to
/// edit on. Null otherwise.
/// </param>
public sealed record DevicePanelHoldBatchFailed(
    string Message,
    DevicePanelHoldBatchProgress Saved,
    IReadOnlyList<DevicePanelHold>? Current = null);
