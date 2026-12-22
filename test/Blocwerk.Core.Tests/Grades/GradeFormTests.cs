// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Helpers;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>Switching the scale of the edit form changes what it shows, not what it saves; a pick is saved as picked.</summary>
public sealed class GradeFormTests
{
    [Fact]
    public async Task SwitchingTheScale_ShowsTheOtherLabels_AndSavesWhatWasThere()
    {
        await using var form = await GradeForm.OpenAsync("6A", "6A", "6B+");

        await form.ScaleAsync(font: false);

        Assert.Equal("V2 V2 V4+", await form.ShownAsync());
        Assert.Equal("6A", form.Grade);
        Assert.Equal(["6A", "6B+"], form.Laps);

        await form.ScaleAsync(font: true);
        Assert.Equal("6A 6A 6B+", await form.ShownAsync());
    }

    [Fact]
    public async Task AStoredVGrade_StaysOne_WhenShownInFont()
    {
        await using var form = await GradeForm.OpenAsync("V2", "V3");

        await form.ScaleAsync(font: true);

        Assert.Equal("5+ 6A+", await form.ShownAsync());
        Assert.Equal("V2", form.Grade);
        Assert.Equal(["V3"], form.Laps);
    }

    [Fact]
    public async Task ANewPick_IsSavedAsPicked()
    {
        await using var form = await GradeForm.OpenAsync("6A", "6A", "6C");
        await form.ScaleAsync(font: false);

        await form.PickAsync("V3");
        await form.PickLapAsync(1, "V6");

        Assert.Equal("V3", form.Grade);
        Assert.Equal(["6A", "V6"], form.Laps);

        await form.PickAsync("V2"); // back to the label it opened with
        Assert.Equal("6A", form.Grade);
    }

    /// <summary>"V2" would be taken for the stored 6A, so the form says 5+.</summary>
    [Fact]
    public async Task AGradeChangedToOneWithTheSameVLabel_IsSavedInFont()
    {
        await using var form = await GradeForm.OpenAsync("6A", "6A");
        await form.PickAsync("5+");
        await form.PickLapAsync(0, "5+");

        await form.ScaleAsync(font: false);

        Assert.Equal("V2 V2", await form.ShownAsync());
        Assert.Equal("5+", form.Grade);
        Assert.Equal(["5+"], form.Laps);
    }

    /// <summary>
    /// A form restored after an update opens with what was in it (6A+), not with what is stored (6A): the save compares with
    /// the stored grade and would keep 6A for "V2".
    /// </summary>
    [Fact]
    public async Task ARestoredForm_SavesAFontPickInFont_WhereItsVLabelIsShared()
    {
        await using var form = await GradeForm.OpenAsync("6A+", "6A+", "6A+");
        await form.PickAsync("5+");
        await form.PickLapAsync(0, "5+");
        await form.PickLapAsync(1, "6B");

        await form.ScaleAsync(font: false);

        Assert.Equal("V2 V2 V4-", await form.ShownAsync());
        Assert.Equal("5+", GradeScale.KeepStored(form.Grade, "6A"));
        Assert.Equal(["5+", "V4-"], LapGrades.KeepStored(form.Laps, ["6A", "6A"]));
    }

    [Fact]
    public async Task AVGradePickedInV_StaysOne_AlsoOnTheLapsAddedAfterIt()
    {
        await using var form = await GradeForm.OpenAsync(null);
        await form.ScaleAsync(font: false);

        await form.PickAsync("V2");
        await form.CircuitAsync(on: true);
        await form.AddLapAsync();

        Assert.Equal("V2", form.Grade);
        Assert.Equal(["V2", "V2"], form.Laps);
    }

    [Fact]
    public async Task ANewBouldersGrade_KeepsWhatWasPicked_InEitherScale()
    {
        await using var form = await GradeForm.OpenAsync(null);
        await form.ScaleAsync(font: false);
        Assert.Null(form.Grade);

        await form.ScaleAsync(font: true);
        await form.PickAsync("6A");
        await form.CircuitAsync(on: true);
        await form.AddLapAsync();
        await form.PickLapAsync(1, "6B");
        await form.ScaleAsync(font: false);

        Assert.Equal("V2 V2 V4-", await form.ShownAsync());
        Assert.Equal("6A", form.Grade);
        Assert.Equal(["6A", "V4-"], form.Laps);
    }

    [Fact]
    public async Task AnUnknownGrade_StaysAsItIs()
    {
        await using var form = await GradeForm.OpenAsync("project", "project");

        await form.ScaleAsync(font: false);

        Assert.Equal("project", form.Grade);
        Assert.Equal(["project"], form.Laps);
    }
}
