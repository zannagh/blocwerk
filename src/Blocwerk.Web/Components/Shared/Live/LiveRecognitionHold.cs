// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition.Live;
using Blocwerk.Core.Recognition.Pull;

namespace Blocwerk.Web.Components.Shared.Live;

/// <summary>One hold for js/live-recognition.js, in shares of the photo. Short names: a big wall sends 1,200 of them.</summary>
/// <param name="Id">Its number in the attempt.</param>
/// <param name="X">Centre across.</param>
/// <param name="Y">Centre down.</param>
/// <param name="W">The box's width.</param>
/// <param name="H">The box's height.</param>
/// <param name="V">Whether it is a volume.</param>
/// <param name="T">Whether its outline was looked for.</param>
/// <param name="S">The outline as offsets from the centre, across and down in turn; null for none.</param>
/// <param name="I">The outline's inner rings, as the outline; null for none.</param>
/// <param name="C">The colour key, or null.</param>
/// <param name="P">The suggested pull direction, across and down; null while none was asked for or answered.</param>
/// <param name="M">How it is shown: "sure", "unsure", or "none" for a hold nobody knows the direction of; null without one.</param>
internal sealed record LiveRecognitionHold(
    int Id, double X, double Y, double W, double H, bool V, bool T, IReadOnlyList<double>? S, IReadOnlyList<IReadOnlyList<double>>? I, string? C,
    IReadOnlyList<double>? P, string? M)
{
    /// <summary>The hold as the browser gets it.</summary>
    public static LiveRecognitionHold Of(RecognitionPreviewHold hold) =>
        new(
            hold.Id,
            Short(hold.X),
            Short(hold.Y),
            Short(hold.Width),
            Short(hold.Height),
            hold.Volume,
            hold.Traced,
            hold.Shape is null ? null : Flat(hold.Shape),
            hold.ShapeHoles is null ? null : [.. hold.ShapeHoles.Select(Flat)],
            hold.Color,
            hold.ProposedPull is { } pull ? [Short(pull.Dx), Short(pull.Dy)] : null,
            hold.ProposedPull is null ? null : MarkOf(hold.ProposedPullCertainty));

    private static string MarkOf(double? certainty) => certainty switch
    {
        >= PullMarks.Plain => "sure",
        >= PullMarks.Unsure => "unsure",
        _ => "none",
    };

    private static IReadOnlyList<double> Flat(IReadOnlyList<ShapePoint> ring) => [.. ring.SelectMany(p => new[] { Short(p.Dx), Short(p.Dy) })];

    // Less than half a pixel of a photo 4,000 pixels wide.
    private static double Short(double share) => Math.Round(share, 4);
}
