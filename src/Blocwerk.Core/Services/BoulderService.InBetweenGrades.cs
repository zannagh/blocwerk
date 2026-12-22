// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// Which walls take in-between grades ("6B+/6C"). One is stored when the wall allows them or the boulder already has it, so
/// switching them off takes nothing away. Whole grades and any other text pass, as before.
/// </summary>
public partial class BoulderService
{
    /// <summary>The refusal of an in-between grade on a wall that does not allow them.</summary>
    public const string WholeGradesOnlyMessage = "This wall uses whole grades only.";

    /// <summary>
    /// What a setter is told when a boulder they filled in earlier was saved with whole grades, because the wall no longer
    /// allows in-between ones; null when it was saved as sent.
    /// </summary>
    /// <param name="saved">The stored boulder.</param>
    /// <param name="grade">The grade that was sent.</param>
    /// <param name="lapGrades">The lap grades that were sent.</param>
    /// <returns>The note, or null.</returns>
    public static string? LoweredNote(Boulder saved, string? grade, IReadOnlyList<string?>? lapGrades)
    {
        var lowered = (InBetweenGrades.Is(grade?.Trim()) && !SameGrade(grade, saved.Grade))
            || (lapGrades ?? []).Zip(saved.LapGrades ?? []).Any(g => InBetweenGrades.Is(g.First?.Trim()) && !SameGrade(g.First, g.Second));
        return lowered ? $"“{saved.Name}” was saved as {LapGrades.Label(saved.Grade, saved.LapGrades)}: this wall uses whole grades only now." : null;
    }

    /// <summary>The grades to store: as sent, or lowered to the easier neighbour for a form filled in earlier.</summary>
    /// <param name="db">The context.</param>
    /// <param name="wallId">The boulder's wall.</param>
    /// <param name="hasIt">The boulder whose grades may stay: itself, or a variant's original.</param>
    /// <param name="sent">The grade and the lap grades as sent.</param>
    /// <param name="filledInEarlier">True for a form saved from the offline queue or before an update: it is never refused for this.</param>
    private static async Task<(string? Grade, IReadOnlyList<string?>? LapGrades)> SettleInBetweenAsync(
        BlocwerkDbContext db,
        Guid wallId,
        Guid? hasIt,
        (string? Grade, IReadOnlyList<string?>? LapGrades) sent,
        bool filledInEarlier)
    {
        var between = (sent.LapGrades ?? []).Append(sent.Grade).Where(g => InBetweenGrades.Is(g?.Trim())).ToList();
        if (between.Count == 0 || await db.Walls.AnyAsync(w => w.Id == wallId && w.AllowInBetweenGrades))
        {
            return sent;
        }

        var kept = await db.Boulders.AsNoTracking()
            .Where(b => b.Id == hasIt && b.WallId == wallId)
            .Select(b => new { b.Grade, b.LapGrades })
            .FirstOrDefaultAsync();
        var had = (kept?.LapGrades ?? []).Append(kept?.Grade).ToList();
        if (!filledInEarlier && between.Any(g => !had.Any(h => SameGrade(g, h))))
        {
            throw new UserFacingException(WholeGradesOnlyMessage);
        }

        string? Settle(string? grade) => had.Any(h => SameGrade(grade, h)) ? grade : InBetweenGrades.Lowered(grade?.Trim());
        return (Settle(sent.Grade), sent.LapGrades?.Select(Settle).ToList());
    }

    // By the place on the scale, not the text: a picker writes the same grade in the other scale when the scale is switched.
    private static bool SameGrade(string? a, string? b) =>
        !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) && FontOf(a.Trim()) == FontOf(b.Trim());

    private static string FontOf(string grade) => GradeScale.ToFont(grade) ?? grade;
}
