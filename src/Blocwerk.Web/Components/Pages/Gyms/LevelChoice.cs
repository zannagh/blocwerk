// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// The level and the exact grade in a boulder's form, in a gym with grades of its own: what the form shows, and what of it is
/// sent. Only what somebody picked is: the level a boulder has, sent without a grade, would make an exact grade a rough one.
/// </summary>
/// <param name="levels">The levels offered, with the one the boulder has.</param>
/// <param name="had">The level it has; null for a new boulder.</param>
/// <param name="hadGrade">The grade it has, or null.</param>
public sealed class LevelChoice(IReadOnlyList<GymGradeLevel> levels, BoulderLevel? had = null, string? hadGrade = null)
{
    private readonly GradeChoice grade = new(hadGrade);
    private Guid? picked;
    private bool gradePicked;

    /// <summary>Gets the level the form shows: the picked one, else the one the boulder will have with what is entered.</summary>
    public Guid? LevelId => picked ?? (Meant is { } own && had is not null && !IsAsBefore(own) ? GradeLevelRules.Fit(levels, own, had.Id)?.Id : had?.Id);

    /// <summary>Gets the boulder's level as its readers will see it, or null while none is picked.</summary>
    public BoulderLevel? Level =>
        Row is { } row ? new BoulderLevel(row.Id, row.Name, row.From, row.To, Meant is not null) : null;

    /// <summary>Gets the exact grade as it will stand, or null for a boulder that has only the level.</summary>
    public string? Meant => gradePicked || (had is { IsExact: true } && (picked is null || picked == had.Id)) ? grade.Meant : null;

    /// <summary>Gets the grade the boulder will count as, or null while no level is picked.</summary>
    public string? CountsAs => Meant ?? Row?.CountsAs;

    /// <summary>
    /// Gets the level to send. Without a pick only beside a grade that is the rough one: alone it reads as no change, and the
    /// boulder would stay rough.
    /// </summary>
    public Guid? LevelToSend => picked is null
        ? gradePicked && had is { IsExact: false } && IsAsBefore(grade.Meant) ? had.Id : null
        : picked == had?.Id && !gradePicked ? null : picked;

    private GymGradeLevel? Row => levels.FirstOrDefault(l => l.Id == LevelId);

    /// <summary>The exact grade in the scale shown, or null.</summary>
    public string? Shown(bool font) => Meant is null ? null : grade.Shown(font);

    /// <summary>The grade to send: only one that was picked.</summary>
    public string? GradeToSend(bool font) => gradePicked ? grade.ToSave(font) : null;

    /// <summary>Picks a level. A grade picked here stays; the one the boulder had belongs to the level it had.</summary>
    public void Pick(Guid level) => picked = level;

    /// <summary>Picks the exact grade, as the scale shown writes it.</summary>
    public void PickGrade(string label)
    {
        grade.Pick(label);
        gradePicked = true;
    }

    /// <summary>Takes the exact grade back: the boulder has only the level shown.</summary>
    public void TakeGradeBack()
    {
        picked = LevelId;
        grade.Pick(null);
        gradePicked = true;
    }

    private bool IsAsBefore(string? own) => own is not null && hadGrade is not null && InFont(own) == InFont(hadGrade);

    private static string InFont(string any) => GradeScale.ToFont(any) ?? any;
}
