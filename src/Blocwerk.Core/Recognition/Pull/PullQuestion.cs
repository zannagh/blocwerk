// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Recognition.Pull;

/// <summary>A stored hold a direction is wanted for.</summary>
/// <param name="HoldId">The hold.</param>
/// <param name="Number">Its number in the live preview.</param>
/// <param name="X">Its centre across the photo.</param>
/// <param name="Y">Its centre down the photo.</param>
/// <param name="Shape">Its outline as offsets from the centre.</param>
/// <param name="Holes">The outline's inner rings, or null.</param>
internal sealed record PullQuestion(
    Guid HoldId, int Number, double X, double Y, IReadOnlyList<Entities.ShapePoint> Shape, IReadOnlyList<IReadOnlyList<Entities.ShapePoint>>? Holes)
{
    /// <summary>
    /// The question for a detected hold, or null for one the model knows nothing about: a foothold, a volume, a circle without
    /// an outline. Asked before the colours are filled in, as a volume is told by the detector's colour.
    /// </summary>
    public static PullQuestion? For(Entities.Hold hold, int number) =>
        hold is { Category: Enums.HoldCategory.Hand, IsVirtual: false, ShapePoints.Count: >= 3 }
        && hold.GetPull() is null
        && !string.Equals(hold.Color, WallTraining.TrainingProposalBuilder.VolumeColor, StringComparison.OrdinalIgnoreCase)
            ? new PullQuestion(hold.Id, number, hold.X, hold.Y, [.. hold.ShapePoints], hold.ShapeHoles)
            : null;
}
