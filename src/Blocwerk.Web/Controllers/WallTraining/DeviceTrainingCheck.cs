// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining.Bundles;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>Answer of <c>GET …/projects/{id}/confirm-check</c>: what Confirm would say now.</summary>
/// <param name="Blocks">Why confirming is refused; empty when it may.</param>
/// <param name="Warnings">What to look at first (blur, unchecked detections, a photo less than half checked).</param>
/// <param name="Holds">Labelled holds.</param>
/// <param name="CheckedHolds">Of those, checked.</param>
/// <param name="Rejected">Detections deleted.</param>
/// <param name="CanConfirm">No blocks.</param>
/// <param name="NoRoom">The one of the blocks no answer settles: the version does not fit into the owner's bytes. Null when it fits.</param>
public sealed record DeviceTrainingCheck(
    IReadOnlyList<string> Blocks, IReadOnlyList<string> Warnings, int Holds, int CheckedHolds, int Rejected, bool CanConfirm,
    string? NoRoom = null)
{
    /// <summary>The service's check.</summary>
    public static DeviceTrainingCheck From(TrainingConfirmCheck c) =>
        new(c.Blocks, c.Warnings, c.Holds, c.CheckedHolds, c.Rejected, c.CanConfirm, c.NoRoom);
}
