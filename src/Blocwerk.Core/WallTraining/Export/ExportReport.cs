// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>report.json of a download: what went in, what was left out and why, and the mark for the next download.</summary>
public sealed class ExportReport(DateTimeOffset? since, DateTimeOffset until)
{
    private readonly Dictionary<string, int> perSplit = [];
    private int labels;
    private int droppedAtEdge;
    private int uncheckedHolds;

    public HashSet<Guid> Exported { get; } = [];

    public List<Guid> Blurry { get; } = [];

    public List<Guid> Missing { get; } = [];

    public void Add(Guid bundleId, string split, ExportFrame frame)
    {
        Exported.Add(bundleId);
        perSplit[split] = perSplit.GetValueOrDefault(split) + 1;
        labels += frame.Labels.Count;
        droppedAtEdge += frame.DroppedAtEdge;
        uncheckedHolds += frame.Unchecked;
    }

    public object Finish(IReadOnlyList<string> mergedGroups, int withdrawn) => new
    {
        since,
        until,
        classes = ExportLabel.ClassNames,
        photos = Exported.Count,
        splits = perSplit,
        labels,
        labelsDroppedAtPaintedEdge = droppedAtEdge,
        uncheckedHoldsNotUsed = uncheckedHolds,
        leftOutBlurry = Blurry,
        leftOutMissing = Missing,
        groupsJoinedWithDifferentSplits = mergedGroups,
        withdrawn,
        note = "Pixels nobody checked, and ignored ones, are grey in images/. A split is kept for good; when groups with different splits join, test wins.",
    };
}
