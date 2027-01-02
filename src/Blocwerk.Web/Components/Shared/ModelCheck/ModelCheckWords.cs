// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text.RegularExpressions;
using Blocwerk.Core.Capture.Scan.Processing;

namespace Blocwerk.Web.Components.Shared.ModelCheck;

/// <summary>The words of the page on which a scan's proposed 3D model is checked.</summary>
public static partial class ModelCheckWords
{
    /// <summary>For everybody who does not administer the wall, also when there is no such wall.</summary>
    public const string AdminsOnly = "Only the wall's owner and admins can check its 3D model.";

    /// <summary>The scan made another model while the page showed the one before.</summary>
    public const string NewModel = "A new model was made from this scan while you were looking. Nothing was changed. Please check the new one.";

    /// <summary>Narrower than this part of its own width, a surface is seen from the side.</summary>
    private const double TurnedAway = 0.5;

    /// <summary>What became of a model that can no longer be confirmed here.</summary>
    /// <param name="state">The state.</param>
    /// <returns>The sentence; null while the model waits.</returns>
    public static string? Sentence(ScanModelCheckState state) => state switch
    {
        ScanModelCheckState.Waits => null,
        ScanModelCheckState.WallHasOther =>
            "This wall has another 3D model by now, so this one cannot be confirmed. Drop it to free the scan. The wall keeps the model it has.",
        ScanModelCheckState.Confirmed => "This 3D model is already confirmed.",
        ScanModelCheckState.Dropped => "This 3D model was dropped.",
        ScanModelCheckState.ImportFailed => "The import of this 3D model failed.",
        ScanModelCheckState.Processing => "This scan is being processed again.",
        ScanModelCheckState.Gone => "This scan is no longer there.",
        ScanModelCheckState.NotWallAdmin => WallScanProcessService.ConfirmNeedsWallAdmin,
        _ => "This scan has no 3D model to check.",
    };

    /// <summary>What the page says first: whether something is asked, or may be missing. It claims to be sure only when the scan's report is.</summary>
    /// <param name="proposal">The model.</param>
    /// <param name="doubts">What the scan's report leaves open.</param>
    /// <returns>One or two sentences.</returns>
    public static string Intro(ScanModelProposal proposal, IReadOnlyCollection<ScanAskReason> doubts) =>
        proposal.Unsure.Count > 0 ? "The scan found these surfaces. It is not sure about the numbered pieces: say which belong to the wall."
        : doubts.Any(d => d is ScanAskReason.ReportIncomplete or ScanAskReason.ScanEnds or ScanAskReason.LeftOut or ScanAskReason.Warnings)
            ? "The scan found these surfaces, but it may not show all of the wall. Compare them with the real one."
        : doubts.Contains(ScanAskReason.Angle) ? "The scan found these surfaces, but not the wall's angle."
        : "The scan found these surfaces and is sure about all of them.";

    /// <summary>What still needs an answer.</summary>
    /// <param name="pieces">How many pieces.</param>
    /// <param name="angle">Whether the angle does.</param>
    /// <returns>A sentence; null when nothing does.</returns>
    public static string? StillOpen(int pieces, bool angle) => (pieces, angle) switch
    {
        (0, false) => null,
        (0, true) => "The angle still needs your answer.",
        (1, false) => "1 piece still needs your answer.",
        (_, false) => $"{pieces} pieces still need your answer.",
        (1, true) => "1 piece and the angle still need your answer.",
        _ => $"{pieces} pieces and the angle still need your answer.",
    };

    /// <summary>A surface's own size, "3.60 × 2.80 m".</summary>
    /// <param name="facet">The surface.</param>
    /// <returns>Width and height.</returns>
    public static string Size(ScanProposalFacet facet) =>
        string.Create(CultureInfo.InvariantCulture, $"{facet.WidthMm / 1000:0.00} × {facet.HeightMm / 1000:0.00} m");

    /// <summary>A surface the scan is sure about, "Main surface, 3.60 × 2.80 m, 35° overhang".</summary>
    /// <param name="facet">The surface.</param>
    /// <returns>Name, size and lean.</returns>
    public static string Surface(ScanProposalFacet facet) => $"{facet.Name}, {SizeAndLean(facet)}";

    /// <summary>A surface's size and lean, without its name.</summary>
    /// <param name="facet">The surface.</param>
    /// <returns>"3.60 × 2.80 m, 35° overhang".</returns>
    public static string SizeAndLean(ScanProposalFacet facet) =>
        facet.AngleDeg is { } angle ? $"{Size(facet)}, {Lean(angle)}" : Size(facet);

    /// <summary>Why the scan is not sure about a piece, and why it may look narrow in the picture.</summary>
    /// <param name="piece">The piece.</param>
    /// <returns>One or two sentences.</returns>
    public static string Doubt(ScanProposalFacet piece)
    {
        var why = string.IsNullOrWhiteSpace(piece.Reason) ? "The scan is not sure about it." : $"The scan is not sure: {piece.Reason.TrimEnd('.')}.";
        if (piece.FrontMm.Count == 0)
        {
            return $"{why} It cannot be shown in the picture.";
        }

        var seen = piece.FrontMm.Max(p => p[0]) - piece.FrontMm.Min(p => p[0]);
        return seen < TurnedAway * piece.WidthMm ? $"{why} It is turned to the side, so it looks narrow in the picture." : why;
    }

    /// <summary>
    /// The scan's own warnings as sentences, its numbered surfaces by their names. Those about unsure pieces are left out:
    /// each piece has its question. The scan warns of nothing it left out, so that is said here.
    /// </summary>
    /// <param name="proposal">The model.</param>
    /// <param name="doubts">What the scan's report leaves open.</param>
    /// <returns>The sentences.</returns>
    public static IEnumerable<string> Warnings(ScanModelProposal proposal, IReadOnlyCollection<ScanAskReason> doubts) => proposal.Warnings
        .Where(w => !string.IsNullOrWhiteSpace(w) && !w.StartsWith("not sure if wall", StringComparison.OrdinalIgnoreCase))
        .Select(w =>
        {
            var named = NumberedSurface().Replace(w.Trim(), m => proposal.Facets.FirstOrDefault(f => f.Id == m.Groups["id"].Value)?.Name ?? m.Value);
            return $"{char.ToUpperInvariant(named[0])}{named[1..].TrimEnd('.')}.";
        })
        .Concat(doubts.Contains(ScanAskReason.LeftOut)
            ? ["The scan left out a larger surface near the wall. If the wall goes on there, drop this model and scan again."] : Array.Empty<string>())
        .Concat(doubts.Contains(ScanAskReason.ReportIncomplete)
            ? ["The scan does not say what it left out. If a part of the wall is missing here, drop this model and scan again."] : Array.Empty<string>());

    /// <summary>The picture in words.</summary>
    /// <param name="proposal">The model.</param>
    /// <param name="answers">The answers so far.</param>
    /// <returns>The surfaces, then each piece with its answer.</returns>
    public static string Picture(ScanModelProposal proposal, ModelCheckAnswers answers)
    {
        var pieces = proposal.Unsure.Select((p, i) => $" Piece {i + 1}: {Answer(answers[p.Id])}.");
        return $"Front view of the wall: {string.Join("; ", proposal.Facets.Select(Surface))}.{string.Concat(pieces)}";
    }

    private static string Answer(bool? keep) => keep switch
    {
        true => "part of the wall",
        false => "left out",
        _ => "not answered",
    };

    private static string Lean(double angle) => Math.Round(angle, MidpointRounding.AwayFromZero) switch
    {
        >= -MeasuredAngleWords.Vertical and <= MeasuredAngleWords.Vertical => "vertical",
        < 0 and var back => $"{-back:0}° slab",
        var over => $"{over:0}° overhang",
    };

    [GeneratedRegex(@"\bsurface (?<id>\w+)(?=:)")]
    private static partial Regex NumberedSurface();
}
