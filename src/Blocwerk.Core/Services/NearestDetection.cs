// <copyright file="NearestDetection.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Core.Services;

/// <summary>
/// The staged detection nearest to an old hold's predicted spot on the new photo, for the update diagnostics (an old hold
/// the matcher proposed nothing for: was a detection near, and what became of it?) and the same-spot rule
/// (<see cref="SameSpotRule"/>).
/// </summary>
/// <param name="OldHoldId">The old hold.</param>
/// <param name="DetectionId">The nearest staged detection.</param>
/// <param name="DistancePx">Its distance from the predicted spot, pixels of the new photo.</param>
/// <param name="OldRadiusPx">The old hold's radius on the new photo.</param>
internal sealed record NearestDetection(Guid OldHoldId, Guid DetectionId, double DistancePx, double OldRadiusPx)
{
    /// <summary>The nearest staged detection to each old hold's predicted spot; none for a panel without detections.</summary>
    /// <param name="oldHoldIds">The old holds (each with a predicted spot in <paramref name="warp"/>).</param>
    /// <param name="warp">The matcher's predicted spot of each old hold on the staged photo, normalized.</param>
    /// <param name="staged">The staged detections of the panel.</param>
    /// <param name="size">The staged photo's size, pixels.</param>
    /// <param name="radiusPx">An old hold's radius on the staged photo.</param>
    /// <returns>One per old hold.</returns>
    public static IEnumerable<NearestDetection> Of(
        IEnumerable<Guid> oldHoldIds,
        IReadOnlyDictionary<Guid, HoldPositionNorm> warp,
        IReadOnlyCollection<Entities.Hold> staged,
        (int Width, int Height) size,
        Func<Guid, double> radiusPx)
    {
        if (staged.Count == 0)
        {
            yield break;
        }

        foreach (var id in oldHoldIds)
        {
            var at = warp[id];
            var (best, distance) = staged
                .Select(h => (h.Id, Distance: Math.Sqrt(Square((h.X - at.X) * size.Width) + Square((h.Y - at.Y) * size.Height))))
                .MinBy(h => h.Distance);
            yield return new NearestDetection(id, best, distance, radiusPx(id));
        }
    }

    private static double Square(double v) => v * v;
}
