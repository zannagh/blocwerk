// <copyright file="TriageFit.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Core.Services;

/// <summary>
/// A detection the triage discarded as inside an old hold no detection carries, but which may be that hold found again: at
/// its spot, of about its size and colour. The session links it to the old hold when the old photo also shows the same
/// there, or asks (whatever the old photo says) when boulders use that hold.
/// </summary>
/// <param name="DetectionId">The staged detection.</param>
/// <param name="OldHoldId">The old hold it lies in.</param>
/// <param name="Score">The old photo's presence score at the spot (the same from <see cref="NewHoldTriage.SameAsOldScore"/>); null when not asked.</param>
public readonly record struct TriageFit(Guid DetectionId, Guid OldHoldId, double? Score)
{
    /// <summary>Whether the old photo shows the same at the spot.</summary>
    public bool LooksSame => Score >= NewHoldTriage.SameAsOldScore;
}
