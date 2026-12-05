// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Pages.WallTraining;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>"Next not checked" follows the hold, and a save that shrinks the list does not move the view.</summary>
public sealed class TrainingFocusCursorTests
{
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();
    private static readonly Guid C = Guid.NewGuid();

    [Fact]
    public void StepsGoAround_AndEachStepIsANewRequest()
    {
        var cursor = new TrainingFocusCursor();

        cursor.Step([A, B, C], 1);
        Assert.Equal((A, 1), (cursor.Hold, cursor.Request));
        cursor.Step([A, B, C], -1);
        Assert.Equal((C, 2), (cursor.Hold, cursor.Request));
        cursor.Step([C], 1);
        Assert.Equal((C, 3), (cursor.Hold, cursor.Request));
    }

    [Fact]
    public void WhenTheLookedAtHoldLeavesTheList_NothingIsFocusedAnew_AndNextGoesOnFromItsPlace()
    {
        var cursor = new TrainingFocusCursor();
        cursor.Step([A, B, C], 1);
        cursor.Step([A, B, C], 1);
        var request = cursor.Request;

        cursor.Follow([A, C]);

        Assert.Null(cursor.Hold);
        Assert.Equal(request, cursor.Request);
        cursor.Step([A, C], 1);
        Assert.Equal(C, cursor.Hold);
    }

    [Fact]
    public void WhenAnotherHoldLeavesTheList_TheLookedAtOneStays()
    {
        var cursor = new TrainingFocusCursor();
        cursor.Step([A, B, C], 1);
        cursor.Step([A, B, C], 1);

        cursor.Follow([B, C]);

        Assert.Equal(B, cursor.Hold);
        Assert.Equal(1, cursor.PlaceIn([B, C]));
        cursor.Step([B, C], 1);
        Assert.Equal(C, cursor.Hold);
    }
}
