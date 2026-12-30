// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>How the grades of a gym's table are written.</summary>
internal static class GradeWords
{
    /// <summary>A stored grade in the reader's scale. Where two Font grades read as one V grade, the Font one stands beside it.</summary>
    public static string Of(string grade, bool font)
    {
        var shown = GradeScale.Display(grade, font);
        return !font && GradeScale.FontGrades.Count(f => GradeScale.Display(f, false) == shown) > 1 ? $"{shown} ({grade})" : shown;
    }

    /// <summary>"6A+ to 6B+", or "at least 7B".</summary>
    public static string Range(string from, string? to, bool font) =>
        to is null ? $"at least {Of(from, font)}" : $"{Of(from, font)} to {Of(to, font)}";

    /// <summary>"41 boulders change from 6B to 6B+".</summary>
    public static string Change(GradeLevelChange change, bool font) => change.From == change.To
        ? $"{change.Boulders} {(change.Boulders == 1 ? "boulder" : "boulders")} at {Of(change.From, font)} with votes: the points can change"
        : $"{change.Boulders} {(change.Boulders == 1 ? "boulder changes" : "boulders change")} from {Of(change.From, font)} to {Of(change.To, font)}";
}
