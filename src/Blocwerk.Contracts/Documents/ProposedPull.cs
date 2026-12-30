// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Contracts.Documents;

/// <summary>A pull direction a model suggests for a hold. Nobody has said it is right: show it apart from one a person set.</summary>
/// <param name="Dx">Across the photo, from the hold's centre to an arrow's tip; only the direction means something.</param>
/// <param name="Dy">Down the photo, in the same way.</param>
/// <param name="Certainty">How sure the model is, 0 to 20: a rank, no percentage. From 6 on a plain suggestion, from 3 on a guess, below 3 the direction is not known.</param>
public sealed record ProposedPull(double Dx, double Dy, double Certainty)
{
    /// <summary>The suggestion of three columns stored side by side, or null when one of them is null.</summary>
    /// <param name="dx">Across the photo.</param>
    /// <param name="dy">Down the photo.</param>
    /// <param name="certainty">How sure the model is.</param>
    /// <returns>The suggestion, or null.</returns>
    public static ProposedPull? Of(double? dx, double? dy, double? certainty) =>
        dx is { } x && dy is { } y && certainty is { } sure ? new ProposedPull(x, y, sure) : null;
}
