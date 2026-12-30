// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Components.Shared.HoldHistory;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>Holds read again while something is pending, values chosen by hand, undo, restacking and Discard.</summary>
public class StaleEditorReviewTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public async Task AHoldReadAgainWhileAnotherIsPending_IsComparedWithWhatIsShownNow()
    {
        using var harness = new WallTestHarness();
        var seeded = await harness.SeedWallAsync(2);
        var (other, hold) = (seeded[0].Clone(), seeded[1].Clone());
        var editor = StaleEditor.Open(harness.WallService, [other, hold]);
        StaleEditor.Call(editor, "ToggleKickboard", other);
        await harness.WallService.UpdateHoldAsync(hold.Id, new HoldEdit
        {
            X = 0,
            Y = 0,
            Radius = 0,
            KeepGeometry = true,
            Color = "blue",
            Pull = new ShapePoint { Dx = 0, Dy = 0.04 },
            ShapePoints = ShapePoint.DefaultOctagon(0.02),
        });
        var readAgain = await StaleEditor.StoredAsync(harness, hold.Id);
        editor.Holds[1] = readAgain;
        StaleEditor.Call(editor, "OnParametersSet");

        StaleEditor.Pick(editor, readAgain);
        StaleEditor.Call(editor, "ClearPull");
        StaleEditor.Call(editor, "ResetShapeToCircle", readAgain);
        await StaleEditor.Save(editor);

        var stored = await StaleEditor.StoredAsync(harness, hold.Id);
        Assert.Equal("blue", stored.Color);
        Assert.Null(stored.PullDy);
        Assert.Null(stored.ShapePoints);
    }

    [Theory]
    [InlineData("OnSelectedColorChange", "red", "Color")]
    [InlineData("OnSelectedMaterialChange", nameof(HoldMaterial.PU), "Material")]
    [InlineData("OnSelectedHandTypeChange", nameof(HoldHandType.Jug), "HandType")]
    [InlineData("SetSelectedCategory", null, "Category")]
    [InlineData("SetHoldName", "seeded", "Name")]
    [InlineData("SetSelectedProduct", null, "HoldProductId")]
    public async Task AValueChosenByHand_IsSaved_AlsoWhenTheTabShowedItAlready(string method, string? value, string field)
    {
        using var harness = new WallTestHarness();
        var shown = await StaleEditorEditsTests.SeedAsync(harness);
        var editor = StaleEditor.Open(harness.WallService, [shown]);
        var wanted = shown.Clone();
        await StaleEditorEditsTests.ChangeEverythingAsync(harness, shown.Id);
        StaleEditor.Pick(editor, shown);

        object?[] args = method switch
        {
            "SetSelectedCategory" => [shown.Category],
            "SetSelectedProduct" => [shown, shown.HoldProductId],
            "SetHoldName" => [shown, value],
            _ => [shown, new ChangeEventArgs { Value = value }],
        };
        StaleEditor.Call(editor, method, args);
        await StaleEditor.Save(editor);

        var stored = await StaleEditor.StoredAsync(harness, shown.Id);
        Assert.DoesNotContain(field, StaleEditorEditsTests.Differences(wanted, stored));
    }

    [Theory]
    [InlineData("colour")]
    [InlineData("material")]
    public async Task ColourAndMaterial_AreWrittenTogether(string edit)
    {
        using var harness = new WallTestHarness();
        var shown = await StaleEditorEditsTests.SeedAsync(harness);
        var editor = StaleEditor.Open(harness.WallService, [shown]);
        await StaleEditorEditsTests.ChangeEverythingAsync(harness, shown.Id);

        StaleEditorEditsTests.Edit(editor, shown, edit);
        await StaleEditor.Save(editor);

        var stored = await StaleEditor.StoredAsync(harness, shown.Id);
        Assert.Equal((shown.Color, shown.Material), (stored.Color, stored.Material));
    }

    [Fact]
    public async Task AChoiceTakenBackBeforeTheSave_IsNotSent()
    {
        using var harness = new WallTestHarness();
        var shown = await StaleEditorEditsTests.SeedAsync(harness);
        var editor = WithUndo(StaleEditor.Open(harness.WallService, [shown]));
        await StaleEditorEditsTests.ChangeEverythingAsync(harness, shown.Id);
        var others = await StaleEditor.StoredAsync(harness, shown.Id);
        StaleEditorEditsTests.Edit(editor, shown, "name");
        StaleEditor.Call(editor, "CloseHistoryStep");
        StaleEditorEditsTests.Edit(editor, shown, "colour");
        Undo(editor);

        await StaleEditor.Save(editor);

        var stored = await StaleEditor.StoredAsync(harness, shown.Id);
        Assert.Equal(["Name"], StaleEditorEditsTests.Differences(others, stored));
    }

    [Fact]
    public async Task AHoldTakenOffItsBase_IsSaved_AndNothingElseOfIt()
    {
        using var harness = new WallTestHarness();
        var seeded = await harness.SeedWallAsync(2);
        var (on, hold) = (seeded[0].Id, seeded[1].Id);
        await harness.WallService.UpdateHoldAsync(hold, new HoldEdit { X = 0, Y = 0, Radius = 0, KeepGeometry = true, StackedOn = (Guid?)on });
        var shown = await StaleEditor.StoredAsync(harness, hold);
        var editor = StaleEditor.Open(harness.WallService, [await StaleEditor.StoredAsync(harness, on), shown]);
        await harness.WallService.UpdateHoldAsync(hold, new HoldEdit { X = 0, Y = 0, Radius = 0, KeepGeometry = true, Color = "green" });

        StaleEditor.Call(editor, "TakeOffBase", shown);
        await StaleEditor.Save(editor);

        var stored = await StaleEditor.StoredAsync(harness, hold);
        Assert.Null(stored.StackedOnHoldId);
        Assert.Equal("green", stored.Color);
    }

    [Fact]
    public async Task DiscardInAnEditorOpenedOnAnOutline_KeepsTheStartingOutline()
    {
        using var harness = new WallTestHarness();
        var shown = (await harness.SeedWallAsync(1))[0].Clone();
        var editor = StaleEditor.Open(harness.WallService, [shown]);
#pragma warning disable BL0005
        editor.InitialShapeEditHoldId = shown.Id;
#pragma warning restore BL0005
        StaleEditor.Call(editor, "ApplyInitialShapeEdit");

        StaleEditor.Call(editor, "DiscardChanges");

        Assert.Equal(8, editor.Holds[0].ShapePoints?.Count);
    }

    [Fact]
    public async Task AnOutlineTakenAsItIs_LeavesWhatWasSavedMeanwhile()
    {
        using var harness = new WallTestHarness();
        var shown = (await harness.SeedWallAsync(1))[0].Clone();
        var editor = StaleEditor.Open(harness.WallService, [shown]);
#pragma warning disable BL0005
        editor.InitialShapeEditHoldId = shown.Id;
#pragma warning restore BL0005
        StaleEditor.Call(editor, "ApplyInitialShapeEdit");
        await harness.WallService.UpdateHoldAsync(shown.Id, new HoldEdit { X = 0, Y = 0, Radius = 0, KeepGeometry = true, Color = "green" });

        await StaleEditor.Save(editor);

        var stored = await StaleEditor.StoredAsync(harness, shown.Id);
        Assert.Equal("green", stored.Color);
        Assert.Equal(8, stored.ShapePoints?.Count);
    }

    // Undo is the new face's: without a page, the editor is told by hand that it has it.
    private static WallPhotoEditor WithUndo(WallPhotoEditor editor)
    {
#pragma warning disable BL0005
        editor.CanEdit = true;
#pragma warning restore BL0005
        Set(editor, "InstallationSettings", new BlocwerkSettings());
        Set(editor, "HistoryServices", new ServiceCollection().BuildServiceProvider());
        return editor;
    }

    private static void Set(WallPhotoEditor editor, string property, object value) =>
        typeof(WallPhotoEditor).GetProperty(property, Private)!.SetValue(editor, value);

    private static void Undo(WallPhotoEditor editor)
    {
        StaleEditor.Call(editor, "CloseHistoryStep");
        var history = (WallEditHistory)typeof(WallPhotoEditor).GetProperty("EditHistory", Private)!.GetValue(editor)!;
        Assert.NotNull(history.Undo(editor.Holds, editor.EditLists));
    }
}
