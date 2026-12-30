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
    private int pulls;
    private int squeezes;

    public HashSet<Guid> Exported { get; } = [];

    /// <summary>What each exported photo may be trained for.</summary>
    public Dictionary<Guid, IReadOnlyList<string>> TrainFor { get; } = [];

    public List<Guid> Blurry { get; } = [];

    public List<Guid> Missing { get; } = [];

    public List<Guid> Damaged { get; } = [];

    public List<Guid> WithdrawnMeanwhile { get; } = [];

    /// <summary>Photos resembling earlier ones in different splits: left out, so no near-copy sits on both sides.</summary>
    public List<Guid> SplitConflicts { get; } = [];

    public void Add(Guid bundleId, string split, ExportFrame frame)
    {
        Exported.Add(bundleId);
        TrainFor[bundleId] = frame.TrainFor;
        perSplit[split] = perSplit.GetValueOrDefault(split) + 1;
        labels += frame.Labels.Count;
        droppedAtEdge += frame.DroppedAtEdge;
        uncheckedHolds += frame.Unchecked;
        pulls += frame.Labels.Count(l => l.Pull is not null);
        squeezes += frame.Labels.Count(l => l.Squeeze is not null);
    }

    /// <summary>How many exported photos were given for finding holds alone.</summary>
    public int ForHoldsOnly => TrainFor.Values.Count(p => !p.Contains(TrainingPurposes.Outlines));

    /// <summary>The download's README.txt: what the label files leave out, and for how many photos.</summary>
    public string Readme() =>
        $"{ForHoldsOnly} of the {Exported.Count} photos in this download were given for finding holds alone.\n"
        + "Their labels are boxes, without outlines and without pull directions: in coco/ they have no segmentation, in labels/ they are\n"
        + "the four corners of the box, in label-studio/ they are rectangles. Do not train outlines or pull directions with them, also\n"
        + "not with the outlines in their bundles/. split.json names them: their trainFor is [\"holds\"] alone.\n";

    public object Finish(int withdrawn) => new
    {
        since,
        until,
        classes = ExportLabel.ClassNames,
        photos = Exported.Count,
        photosForHoldsOnly = ForHoldsOnly,
        splits = perSplit,
        labels,
        labelsDroppedAtPaintedEdge = droppedAtEdge,
        uncheckedHoldsNotUsed = uncheckedHolds,
        labelsWithPull = pulls,
        labelsWithSqueeze = squeezes,
        leftOutBlurry = Blurry,
        leftOutMissing = Missing,
        leftOutDamaged = Damaged,
        leftOutWithdrawnMeanwhile = WithdrawnMeanwhile,
        leftOutLikePhotosInDifferentSplits = SplitConflicts,
        withdrawn,
        note = "Pixels nobody checked, and ignored ones, are grey in images/. A photo's split never changes once exported; a new photo like earlier ones takes their split, or is left out when they are in different splits.",
    };
}
