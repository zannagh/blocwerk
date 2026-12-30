// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// Every kind of edit: what it changes is saved, and nothing else of the hold, whether or not somebody else changed the
/// hold since the editor was opened.
/// </summary>
public class StaleEditorEditsTests
{
    private const string Geometry = "X Y Radius";

    private static readonly string[] Editable =
    [
        "X", "Y", "Radius", "ShapePoints", "ShapeControlPoints", "Name", "Color", "ProposedColor", "Material", "HandType",
        "Category", "IsOnKickboard", "PullDx", "PullDy", "SqueezeDx", "SqueezeDy", "HoldProductId",
    ];

    public static TheoryData<string, string> Edits => new()
    {
        { "kickboard", "IsOnKickboard" },
        { "category", "Category" },
        { "colour", "Color Material" },
        { "material", "Material Color" },
        { "hand type", "HandType" },
        { "name", "Name" },
        { "pull", "PullDx PullDy" },
        { "no pull", "PullDx PullDy" },
        { "no squeeze", "SqueezeDx SqueezeDy" },
        { "no product", "HoldProductId" },
        { "move", Geometry },
        { "radius", Geometry + " ShapePoints ShapeControlPoints" },
        { "circle", "ShapePoints ShapeControlPoints" },
        { "smooth", "ShapePoints ShapeControlPoints" },
    };

    [Theory]
    [MemberData(nameof(Edits))]
    public async Task WithNothingSavedMeanwhile_TheEditIsSaved(string edit, string fields)
    {
        using var harness = new WallTestHarness();
        var shown = await SeedAsync(harness);
        var before = shown.Clone();
        var editor = StaleEditor.Open(harness.WallService, [shown]);
        Edit(editor, shown, edit);
        var expected = shown.Clone();
        await StaleEditor.Save(editor);

        var stored = await StaleEditor.StoredAsync(harness, shown.Id);
        Assert.Empty(Differences(expected, stored));
        Assert.Subset(fields.Split(' ').ToHashSet(), Differences(before, stored));
        Assert.NotEmpty(Differences(before, stored));
    }

    [Theory]
    [MemberData(nameof(Edits))]
    public async Task WithEverythingSavedMeanwhile_OnlyTheEditIsWritten(string edit, string fields)
    {
        using var harness = new WallTestHarness();
        var shown = await SeedAsync(harness);
        var editor = StaleEditor.Open(harness.WallService, [shown]);
        await ChangeEverythingAsync(harness, shown.Id, edit);
        var others = await StaleEditor.StoredAsync(harness, shown.Id);
        Edit(editor, shown, edit);
        var expected = shown.Clone();
        await StaleEditor.Save(editor);

        var stored = await StaleEditor.StoredAsync(harness, shown.Id);
        var written = fields.Split(' ').ToHashSet();
        Assert.NotEmpty(Differences(others, stored));
        Assert.Subset(written, Differences(others, stored));
        Assert.Empty(Differences(expected, stored).Intersect(written));
    }

    [Fact]
    public async Task ASecondSave_WritesOnlyWhatWasChangedSinceTheFirst()
    {
        using var harness = new WallTestHarness();
        var shown = await SeedAsync(harness);
        var editor = StaleEditor.Open(harness.WallService, [shown]);
        Edit(editor, shown, "name");
        await StaleEditor.Save(editor);
        await ChangeEverythingAsync(harness, shown.Id);
        var others = await StaleEditor.StoredAsync(harness, shown.Id);

        Edit(editor, shown, "colour");
        await StaleEditor.Save(editor);

        Assert.Equal(["Color", "Material"], Differences(others, await StaleEditor.StoredAsync(harness, shown.Id)));
    }

    [Fact]
    public async Task ASaveThatFailed_IsSentAgain_AndStillOnlyWhatWasChanged()
    {
        using var harness = new WallTestHarness();
        var shown = await SeedAsync(harness);
        var walls = FailingCallProxy<IWallService>.Wrap(harness.WallService, nameof(IWallService.UpdateHoldAsync), 1, new TimeoutException());
        var editor = StaleEditor.Open(walls, [shown]);
        Edit(editor, shown, "name");
        await StaleEditor.Save(editor);
        await ChangeEverythingAsync(harness, shown.Id);
        var others = await StaleEditor.StoredAsync(harness, shown.Id);

        await StaleEditor.Save(editor);

        var stored = await StaleEditor.StoredAsync(harness, shown.Id);
        Assert.Equal(["Name"], Differences(others, stored));
        Assert.Equal("mine", stored.Name);
    }

    [Fact]
    public async Task AnEditorOpenedOnAnOutline_SavesIt_AlsoWithALaterEdit()
    {
        using var harness = new WallTestHarness();
        var seeded = (await harness.SeedWallAsync(1))[0];
        var shown = seeded.Clone();
        var editor = StaleEditor.Open(harness.WallService, [shown]);
#pragma warning disable BL0005
        editor.InitialShapeEditHoldId = shown.Id;
#pragma warning restore BL0005
        StaleEditor.Call(editor, "ApplyInitialShapeEdit");
        StaleEditor.Call(editor, "ToggleKickboard", shown);
        await StaleEditor.Save(editor);

        var stored = await StaleEditor.StoredAsync(harness, seeded.Id);
        Assert.True(stored.IsOnKickboard);
        Assert.Equal(shown.ShapePoints!.Count, stored.ShapePoints?.Count);
    }

    internal static HashSet<string> Differences(Hold a, Hold b) => [.. HoldFields.Differences(a, b).Intersect(Editable)];

    internal static async Task<Hold> SeedAsync(WallTestHarness harness)
    {
        var id = (await harness.SeedWallAsync(1))[0].Id;
        var seeded = State(0.3, "red", HoldMaterial.PU, 0, "seeded", 0.04) with { Product = await AddProductAsync(harness, "seeded") };
        await harness.WallService.UpdateHoldAsync(id, seeded);
        return await StaleEditor.StoredAsync(harness, id);
    }

    // Somebody else's save. Not to the very value the editor is about to set, or the case would prove nothing.
    internal static async Task ChangeEverythingAsync(WallTestHarness harness, Guid id, string edit = "")
    {
        var other = State(0.7, "green", HoldMaterial.Wood, 1, "theirs", 0.05) with
        {
            IsOnKickboard = edit != "kickboard",
            Category = edit == "category" ? HoldCategory.Hand : HoldCategory.Foot,
            Product = await AddProductAsync(harness, "theirs"),
        };
        await harness.WallService.UpdateHoldAsync(id, other);
    }

    private static async Task<Guid> AddProductAsync(WallTestHarness harness, string name)
    {
        var maker = new HoldManufacturer { Name = "Maker " + name, CreatedByUserId = harness.Owner.Id };
        var product = new HoldProduct { ManufacturerId = maker.Id, Name = name, CreatedByUserId = harness.Owner.Id };
        await using var db = harness.DbContextFactory.CreateDbContext();
        db.CurrentUserId = harness.Owner.Id;
        db.AddRange(maker, product);
        await db.SaveChangesAsync();
        return product.Id;
    }

    private static HoldEdit State(double x, string color, HoldMaterial material, int hand, string name, double reach) => new()
    {
        X = x,
        Y = x,
        Radius = reach,
        Color = color,
        Material = material,
        HandType = Enum.GetValues<HoldHandType>()[hand],
        Name = name,
        ShapePoints = ShapePoint.DefaultOctagon(reach),
        Pull = new ShapePoint { Dx = 0, Dy = reach },
        Squeeze = new ShapePoint { Dx = reach, Dy = 0 },
    };

    internal static void Edit(WallPhotoEditor editor, Hold hold, string edit)
    {
        StaleEditor.Pick(editor, hold);
        (string Method, object?[] Args) call = edit switch
        {
            "kickboard" => ("ToggleKickboard", [hold]),
            "category" => ("SetSelectedCategory", [HoldCategory.Foot]),
            "colour" => ("OnSelectedColorChange", [hold, new ChangeEventArgs { Value = "blue" }]),
            "material" => ("OnSelectedMaterialChange", [hold, new ChangeEventArgs { Value = nameof(HoldMaterial.Wood) }]),
            "hand type" => ("OnSelectedHandTypeChange", [hold, new ChangeEventArgs { Value = Enum.GetNames<HoldHandType>()[2] }]),
            "name" => ("SetHoldName", [hold, "mine"]),
            "pull" => ("WritePull", [hold, 0.06, 0.0]),
            "no pull" => ("ClearPull", []),
            "no squeeze" => ("ClearSqueeze", []),
            "no product" => ("SetSelectedProduct", [hold, null]),
            "circle" => ("ResetShapeToCircle", [hold]),
            "smooth" => ("ToggleSmoothOutline", [hold]),
            "radius" => ("OnRadiusChange", [new ChangeEventArgs { Value = "60" }]),
            _ => ("TakeSnapshot", [false]),
        };
        StaleEditor.Call(editor, call.Method, call.Args);
        if (edit == "move")
        {
            hold.X += 0.02;      // as the end of a drag does, which needs a page
            editor.EditLists.Updated.Add(hold.Id);
        }
    }
}
