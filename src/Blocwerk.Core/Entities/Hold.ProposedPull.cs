// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>
/// The pull direction the model suggests, kept apart from the one a person set (<see cref="PullDx"/>): it is no statement about
/// the hold, never training data and never counted as a set arrow. A person who draws, turns, keeps or clears a direction ends
/// the suggestion. Stored like <see cref="PullDx"/>, as an offset in photo fractions of which only the direction means something.
/// </summary>
public partial class Hold
{
    /// <summary>The suggestion across the photo. Null (with <see cref="ProposedPullDy"/>) for none.</summary>
    public double? ProposedPullDx { get; set; }

    /// <summary>The suggestion down the photo. Null (with <see cref="ProposedPullDx"/>) for none.</summary>
    public double? ProposedPullDy { get; set; }

    /// <summary>How sure the model is, 0 to 20 (<see cref="Recognition.Pull.PullMarks"/>). Null without a suggestion.</summary>
    public double? ProposedPullCertainty { get; set; }

    /// <summary>The suggested direction, or null when there is none or a person has set one.</summary>
    /// <returns>A fresh point, or null.</returns>
    public ShapePoint? GetProposedPull() =>
        GetPull() is null && ProposedPullDx is { } dx && ProposedPullDy is { } dy ? new ShapePoint { Dx = dx, Dy = dy } : null;

    /// <summary>Writes the model's suggestion; a hold with a direction of its own gets none.</summary>
    /// <param name="pull">The offset from the centre to the arrow's tip.</param>
    /// <param name="certainty">How sure the model is.</param>
    /// <returns>Whether it was written.</returns>
    public bool ProposePull(ShapePoint pull, double certainty)
    {
        if (GetPull() is not null || !IsValidPull(pull) || !double.IsFinite(certainty))
        {
            return false;
        }

        (ProposedPullDx, ProposedPullDy, ProposedPullCertainty) = (pull.Dx, pull.Dy, certainty);
        return true;
    }

    /// <summary>Forgets the suggestion.</summary>
    public void DropProposedPull() => (ProposedPullDx, ProposedPullDy, ProposedPullCertainty) = (null, null, null);
}
