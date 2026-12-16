// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Capture.Scan.Processing;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// The words for a scan's placement report (<see cref="ScanPlacementReport"/>): its grade, its warning and tip codes, and its
/// size against the stored model. An unknown code is shown as it is: the runner's lists are open.
/// </summary>
public static class ScanPlacementWords
{
    /// <summary>The most tips shown.</summary>
    public const int MaxTips = 3;

    private static readonly Dictionary<string, string> Warnings = new(StringComparer.Ordinal)
    {
        ["few-holds-found"] = "few of the wall's holds were found again",
        ["holds-in-one-line"] = "the holds found again lie close to one line",
        ["size-unpinned"] = "no two opposite faces of the wall confirm its size",
        ["size-unconfirmed"] = "the scan's size differs from the stored model and nothing confirms it",
        ["left-out-high"] = "the holds left out of the fit land far from their stored places",
        ["main-plane-off"] = "the main wall's plane does not sit on the scanned surface",
    };

    private static readonly Dictionary<string, string> Tips = new(StringComparer.Ordinal)
    {
        ["film-closer"] = "Film closer, 1–1.5 m from the wall, so the holds stand out.",
        ["cover-whole-wall"] = "Cover the whole wall, left to right and top to bottom.",
        ["film-wall-ends"] = "Film both ends of the wall and the walls beside it.",
        ["move-slowly"] = "Move slowly, in steady light, with no one climbing.",
        ["floor-in-view"] = "Start with the floor and kickboard in view.",
    };

    /// <summary>"Placed by the holds, accuracy about 11.5 mm: good", or for a create job's scan the reference line.</summary>
    public static string Summary(ScanPlacementReport report)
    {
        if (report.Grade == ScanPlacementReport.Reference || report.Method == ScanPlacementReport.Scan)
        {
            return "Reference scan: the wall's 3D model was made from it.";
        }

        var method = report.Method switch
        {
            ScanPlacementReport.Holds => "Placed by the holds",
            ScanPlacementReport.Markers => "Placed by the marker sheets",
            _ => $"Placed ({report.Method})",
        };
        var accuracy = report.AccuracyMm is { } mm ? $", accuracy about {Mm(mm)} mm" : string.Empty;
        return $"{method}{accuracy}: {report.Grade}.";
    }

    /// <summary>The warnings as one sentence, or null when there are none.</summary>
    public static string? WarningLine(ScanPlacementReport report) =>
        report.Warnings.Count == 0
            ? null
            : "Warnings: " + string.Join("; ", report.Warnings.Select(w => Warnings.GetValueOrDefault(w, w))) + ".";

    /// <summary>Up to <see cref="MaxTips"/> tips for a better scan, each once.</summary>
    public static IReadOnlyList<string> TipLines(ScanPlacementReport report) =>
        report.Tips.Select(t => Tips.GetValueOrDefault(t, t)).Distinct(StringComparer.Ordinal).Take(MaxTips).ToList();

    /// <summary>"The scan measured the wall 0.5 % smaller than the stored model (width 5.00 m stored, 4.98 m scanned; …)".</summary>
    public static string? SizeLine(ScanPlacementReport report)
    {
        if (report.SizeVsModel is not { } size)
        {
            return null;
        }

        var percent = size.ScalePercent;
        var direction = percent switch
        {
            < 0 => $"{Mm(-percent)} % smaller than",
            > 0 => $"{Mm(percent)} % larger than",
            _ => "the same size as",
        };
        var parts = new[] { Dimension("width", size.WidthMm), Dimension("height", size.HeightMm) }.OfType<string>().ToList();
        var detail = parts.Count == 0 ? string.Empty : $" ({string.Join("; ", parts)})";
        return $"The scan measured the wall {direction} the stored model{detail}.";
    }

    private static string? Dimension(string name, IReadOnlyList<double>? pair) =>
        pair is [var stored, var scanned] ? $"{name} {Metres(stored)} m stored, {Metres(scanned)} m scanned" : null;

    private static string Metres(double mm) => (mm / 1000).ToString("0.00", CultureInfo.InvariantCulture);

    private static string Mm(double mm) => mm.ToString("0.#", CultureInfo.InvariantCulture);
}
