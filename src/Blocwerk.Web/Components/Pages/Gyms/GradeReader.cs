// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// How one reader is shown the grade of a gym's boulder: the level's name where the gym has grades of its own, else a plain
/// grade. A boulder without a level, as every one is while a gym's grades are off, reads as it always did.
/// </summary>
/// <param name="Font">Whether plain grades are shown on the Font scale, else on the V scale.</param>
/// <param name="SeesLevels">Whether they see a gym's levels. <see cref="For"/> decides it; visitors without an account do.</param>
internal sealed record GradeReader(bool Font, bool SeesLevels = true)
{
    // A dot has room for so many letters.
    private const int DotLetters = 4;

    /// <summary>As this person set it in their profile: the one place that decides whether somebody sees levels.</summary>
    public static GradeReader For(User person) => new(person.PreferFontGrades, SeesLevels: !person.PrefersUsualScaleInGyms);

    /// <summary>What stands for the boulder's grade; null without one.</summary>
    public string? Of(string? grade, BoulderLevel? level) => ByLevel(level) ? level!.Name : Plain(grade, level);

    /// <summary>The same as a dot on a map has room for it.</summary>
    /// <param name="grade">The boulder's grade.</param>
    /// <param name="level">Its level, or null.</param>
    /// <param name="cutsPlain">Whether a plain grade in between is cut too, "6A/" for "6A/6A+".</param>
    public string? OnDot(string? grade, BoulderLevel? level, bool cutsPlain = false)
    {
        if (!ByLevel(level))
        {
            return cutsPlain ? GymMapDot.Short(Plain(grade, level)) : Plain(grade, level);
        }

        // By whole signs: a name can hold an emoji.
        var name = new StringInfo(level!.Name);
        return name.LengthInTextElements > DotLetters ? name.SubstringByTextElements(0, DotLetters - 1) + "\u2026" : name.String;
    }

    /// <summary>What the boulder's page says about its level: "Level 5: 6A+ to 6B+", or the range alone beside a rough plain grade.</summary>
    public string? About(BoulderLevel? level)
    {
        if (level is null)
        {
            return null;
        }

        var range = GradeWords.Range(level.From, level.To, Font);
        return SeesLevels ? $"Level {level.Name}: {range}" : level.IsExact ? null : range;
    }

    /// <summary>"hard" or "soft" for a boulder whose own grade lies above or below its level's range; never at an open top.</summary>
    public string? Mark(string? grade, BoulderLevel? level) =>
        ByLevel(level) && level is { IsExact: true, To: { } to }
            ? GradeLevelRules.Side(level.From, to, grade) switch { > 0 => "hard", < 0 => "soft", _ => null }
            : null;

    /// <summary>
    /// "climbers find it hard" (or "soft") while their votes put the boulder above or below its level's range and nobody has
    /// decided; null when the gym says the same, and never hard or soft at an open top.
    /// </summary>
    /// <param name="grade">The boulder's grade.</param>
    /// <param name="level">Its level, or null.</param>
    /// <param name="votes">The votes on it as the reader may see them, or null.</param>
    public string? ClimbersMark(string? grade, BoulderLevel? level, GradeVoteBlock? votes) =>
        votes?.Average?.CountsAs is { } felt && Mark(felt, level is null ? null : level with { IsExact = true }) is { } side && side != Mark(grade, level)
            ? $"climbers find it {side}"
            : null;

    /// <summary>"climbers say 7C+" beside "at least 7B", while their votes say more than the open top does; null without them.</summary>
    /// <param name="level">The boulder's level, or null.</param>
    /// <param name="votes">The votes on it as the reader may see them, or null.</param>
    public string? ClimbersSay(BoulderLevel? level, GradeVoteBlock? votes) =>
        ByLevel(level) && level is { To: null, IsExact: false } && votes?.Average?.CountsAs is { } felt
            ? $"climbers say {GradeWords.Of(felt, Font)}"
            : null;

    /// <summary>The bubble of a disputed grade. It says a plain grade, so it stands beside no level.</summary>
    public GradeMark? Dispute(GradeMarks marks, string? grade, BoulderLevel? level, Guid boulderId) =>
        ByLevel(level) || grade is null ? null : marks.On(GradeScale.Display(grade, Font), boulderId);

    // "~6B" for a boulder with only a level, and for one at the open top, which says no more than from where, "≥ 7B".
    private string? Plain(string? grade, BoulderLevel? level)
    {
        if (string.IsNullOrEmpty(grade))
        {
            return null;
        }

        var shown = GradeScale.Display(grade, Font);
        return level is not { IsExact: false } ? shown : level.To is null ? $"\u2265 {shown}" : $"~{shown}";
    }

    private bool ByLevel(BoulderLevel? level) => SeesLevels && level is not null;
}
