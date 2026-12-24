// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Helpers;

/// <summary>
/// One grade in a form: the grade that is meant, apart from the scale it is shown in. Switching the scale changes only what
/// is shown. "V2" is both 5+ and 6A, so a form that kept the shown text would save another grade than the one it opened with.
/// </summary>
public sealed class GradeChoice
{
    private readonly string? opened;
    private bool pickedInFont;

    /// <summary>A choice that starts as the grade the form opened with.</summary>
    /// <param name="opened">That grade, usually the stored one; null for a new boulder.</param>
    public GradeChoice(string? opened) => Meant = this.opened = opened;

    /// <summary>The grade that is meant, in either scale; null for none.</summary>
    public string? Meant { get; private set; }

    /// <summary>What the form shows of it.</summary>
    /// <param name="font">True for the Font scale, false for the V scale.</param>
    /// <returns>The label, or null without a grade.</returns>
    public string? Shown(bool font) => string.IsNullOrEmpty(Meant) ? null : GradeScale.Display(Meant, font);

    /// <summary>Takes a picked label. One that reads as the opened grade is that grade.</summary>
    /// <param name="label">The label, in either scale; empty for no grade.</param>
    public void Pick(string? label)
    {
        Meant = string.IsNullOrEmpty(label) ? null : GradeScale.FromLabel(label, opened) ?? label;
        pickedInFont = GradeScale.IsFont(label) == true;
    }

    /// <summary>
    /// The text to save: the opened grade as it was while it is still the one meant, else the label shown, or the Font grade
    /// where the label alone could be read as another one.
    /// </summary>
    /// <param name="font">The scale now shown.</param>
    /// <returns>The grade, or null for none.</returns>
    public string? ToSave(bool font)
    {
        if (Shown(font) is not { } label)
        {
            return null;
        }

        var meant = InFont(Meant!);
        if (!string.IsNullOrEmpty(opened) && InFont(opened) == meant)
        {
            return opened;
        }

        // Picked as 5+ and shown as "V2": the stored grade may be another one than the form opened with (a restored form), and
        // the save would take "V2" for a stored 6A.
        if (pickedInFont && GradeScale.HardestFont(label) != InFont(label))
        {
            return meant;
        }

        return GradeScale.FromLabel(label, opened) is { } read && InFont(read) == meant ? label : meant;
    }

    private static string InFont(string grade) => GradeScale.ToFont(grade) ?? grade;
}
