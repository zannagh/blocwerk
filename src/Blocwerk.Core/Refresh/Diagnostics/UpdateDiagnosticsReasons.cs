// <copyright file="UpdateDiagnosticsReasons.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using System.Globalization;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Refresh.Diagnostics;

/// <summary>The reason, in plain words, for the decision on one old hold in <see cref="UpdateDiagnostics"/>.</summary>
internal static class UpdateDiagnosticsReasons
{
    /// <summary>Why the old hold ended as it did.</summary>
    /// <param name="hold">The old hold as matched.</param>
    /// <param name="decision">The quick review's decision, or null when none was recorded for it.</param>
    /// <param name="thresholds">The thresholds in force.</param>
    /// <returns>The reason.</returns>
    public static string Of(OldHoldDiagnostics hold, CarryoverDecision? decision, IReadOnlyDictionary<string, double> thresholds)
    {
        if (decision is null)
        {
            return "no decision was recorded for it";
        }

        if (decision.Kind == CarryKind.Removed)
        {
            return "removed";
        }

        if (decision.NewHoldId is { } id)
        {
            return Linked(hold.Candidates.FirstOrDefault(c => c.NewHoldId == id), thresholds);
        }

        var outcome = hold.NotFoundOutcome is { } o ? $"; boulders marked for review ({o})" : string.Empty;
        return Kept(hold, thresholds) + outcome;
    }

    private static string Linked(CandidateDiagnostics? c, IReadOnlyDictionary<string, double> t)
    {
        if (c is null)
        {
            return "linked to a detection the matching did not pair it with";
        }

        var look = c.Look is null
            ? "the look check did not judge the pair"
            : $"look {c.Look}, score {Num(c.LookScore)} (same from {Num(t.GetValueOrDefault("look.sameLookMinScore"))})";
        return $"linked: matcher confidence {Num(c.Confidence)}, residual {Num(c.ResidualPx)} px{(c.Unsure ? ", marked unsure by the matcher" : string.Empty)}; {look}";
    }

    private static string Kept(OldHoldDiagnostics hold, IReadOnlyDictionary<string, double> t)
    {
        if (hold.Candidates.Count == 0)
        {
            var spot = hold.SpotScore is { } s
                ? $"; its spot scored {Num(s)} (gone below {Num(t.GetValueOrDefault("look.goneMaxScore"))})"
                : "; its spot was not measured (outside the new photo, or the photo could not be lined up with the old one)";
            return "kept in place: the matcher proposed no detection for it" + spot;
        }

        var dropped = hold.Candidates.Where(c => !c.Kept).ToList();
        if (dropped.Count == hold.Candidates.Count)
        {
            var why = string.Join(", ", dropped.Select(c => c.Mispaired
                ? $"{Short(c.NewHoldId)} looked unchanged since the old photo (score {Num(c.LookScore)})"
                : $"{Short(c.NewHoldId)} judged {c.Look ?? "not at all"} (score {Num(c.LookScore)}, replaced below {Num(t.GetValueOrDefault("look.replacedBelowScore"))})"));
            return "kept in place: the look check took every pair apart: " + why;
        }

        return "kept in place: a pair survived the matching but the quick review did not use it";
    }

    private static string Num(double? value) => value is { } v ? v.ToString("0.###", CultureInfo.InvariantCulture) : "n/a";

    private static string Short(Guid id) => id.ToString("N")[..8];
}
