// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Grades;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>Which rows of the boulder list are marked as disputed.</summary>
public partial class WallDetail
{
    private GradeMarks gradeMarks = GradeMarks.None;

    [Inject]
    private IGradeDisputeReader GradeDisputeReader { get; set; } = null!;

    // Read for a signed-in viewer only; the reader itself turns away a guest and anybody off the wall.
    private async Task LoadGradeMarksAsync()
    {
        if (_isAnonymous || _isGuest)
        {
            gradeMarks = GradeMarks.None;
            return;
        }

        try
        {
            gradeMarks = GradeMarks.Of(await GradeDisputeReader.ForWallAsync(WallId));
        }
        catch (Exception ex)
        {
            // The marks are an extra: without them the list still stands.
            Logger.LogWarning(ex, "Could not read the disputed grades of wall {WallId}", WallId);
            gradeMarks = GradeMarks.None;
        }
    }
}
