// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Helpers;

namespace Blocwerk.Core.Grades;

/// <summary>Which mark a grade label gets, from the disputes a reader may see.</summary>
public sealed class GradeMarks
{
    /// <summary>No marks: nothing is disputed, or the reader sees no votes.</summary>
    public static readonly GradeMarks None = new([]);

    private readonly ILookup<Guid, GradeDispute> disputes;

    private GradeMarks(IEnumerable<GradeDispute> found)
    {
        disputes = found.ToLookup(d => d.BoulderId);
    }

    /// <summary>The marks of a list's disputes.</summary>
    /// <param name="found">The disputes.</param>
    public static GradeMarks Of(IEnumerable<GradeDispute> found) => new(found);

    /// <summary>The marks of one boulder's vote blocks.</summary>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="blocks">Its blocks; one without an <see cref="GradeVoteBlock.Average"/> gets no mark.</param>
    public static GradeMarks Of(Guid boulderId, IEnumerable<GradeVoteBlock> blocks) => new(blocks
        .Where(b => b.Average is not null && b.SetGrade is not null)
        .Select(b => new GradeDispute(boulderId, b.Lap, b.SetGrade!, b.Average!.CountsAs)));

    /// <summary>The mark on a label that stands for one boulder, or for it and its variants.</summary>
    /// <param name="shown">The label on screen; null or empty gets no mark.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="lapGrades">Its lap grades; with some, the label is a range.</param>
    /// <param name="variantIds">The variants the label stands for, too.</param>
    public GradeMark? On(string? shown, Guid boulderId, IReadOnlyList<string>? lapGrades = null, IReadOnlyList<Guid>? variantIds = null)
    {
        if (string.IsNullOrEmpty(shown))
        {
            return null;
        }

        if (lapGrades is { Count: > 0 } || variantIds is { Count: > 0 })
        {
            return disputes.Contains(boulderId) || (variantIds ?? []).Any(disputes.Contains) ? GradeMark.OneOfSeveral(shown) : null;
        }

        return OnLap(shown, boulderId, 1);
    }

    /// <summary>The mark on the grade of one number of laps.</summary>
    /// <param name="shown">The label on screen. The bubble speaks in its scale.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="lap">The graded number of laps.</param>
    public GradeMark? OnLap(string shown, Guid boulderId, int lap) =>
        disputes[boulderId].Where(d => d.Lap == lap).Select(d => GradeMark.Exact(shown, InScaleOf(shown, d))).FirstOrDefault();

    // Null while it reads like the set grade: on the V scale 5+ and 6A are both V2.
    private static string? InScaleOf(string shown, GradeDispute dispute)
    {
        if (dispute.CountsAs is null)
        {
            return null;
        }

        var font = GradeScale.IsFont(shown) ?? true;
        var label = GradeScale.Display(dispute.CountsAs, font);
        return label == GradeScale.Display(dispute.SetGrade, font) ? null : label;
    }
}
