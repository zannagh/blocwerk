// <copyright file="TriageFitSelection.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Core.Services;

/// <summary>
/// Which of the triage's fits (<see cref="TriageFit"/>) the session may take: never two links for one hold. A fit counts
/// only for an old hold the matcher found no twin for and no look finding speaks about, and for a detection that is no
/// twin yet; and only one to one: an old hold two detections fit, or a detection that fits two old holds, takes none of
/// them (they stay dropped, as before).
/// </summary>
internal static class TriageFitSelection
{
    /// <summary>The fits that may be taken.</summary>
    /// <param name="fits">The triage's fits.</param>
    /// <param name="notFound">The old holds the matcher found no twin for.</param>
    /// <param name="twins">The detections already carried onto.</param>
    /// <param name="spoken">The old holds a look finding speaks about.</param>
    /// <returns>The fits, one to one.</returns>
    public static List<TriageFit> Select(
        IEnumerable<TriageFit> fits, IReadOnlySet<Guid> notFound, IReadOnlySet<Guid> twins, IReadOnlySet<Guid> spoken)
    {
        var open = fits.Where(f => notFound.Contains(f.OldHoldId) && !spoken.Contains(f.OldHoldId) && !twins.Contains(f.DetectionId)).ToList();
        var holdsFitOnce = open.GroupBy(f => f.OldHoldId).Where(g => g.Count() == 1).Select(g => g.Key).ToHashSet();
        var detectionsFitOnce = open.GroupBy(f => f.DetectionId).Where(g => g.Count() == 1).Select(g => g.Key).ToHashSet();
        return open.Where(f => holdsFitOnce.Contains(f.OldHoldId) && detectionsFitOnce.Contains(f.DetectionId)).ToList();
    }
}
