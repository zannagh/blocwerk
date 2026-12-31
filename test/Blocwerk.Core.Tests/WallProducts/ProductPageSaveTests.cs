// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IO.Pipelines;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Web.Components.Pages.Administration;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Components.Shared.HoldProducts;
using Blocwerk.Web.Components.Shared.HoldTools;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>What the product forms write, and when they let themselves be saved.</summary>
public sealed class ProductPageSaveTests
{
    private static readonly HoldProductView Shared =
        new(Guid.NewGuid(), Guid.NewGuid(), "Euro Holds", "Crimp", "https://shared.example/", null);

    [Fact]
    public async Task TheDetails_AreFilledFromTheSharedProduct_NotFromTheWallsVersion()
    {
        var pages = new ProductPages();
        var (wall, hold) = (Guid.NewGuid(), Guid.NewGuid());
        var rejected = Shared with { Approval = HoldApproval.Rejected };
        pages.Walls.GetAsync(wall, Shared.Id).Returns(rejected with { Name = "Our crimp", BuyUrl = null });
        pages.Products.GetAsync(Shared.Id).Returns(rejected);
        pages.Products.CanEditAsync(Shared.Id).Returns(true);
        pages.Products.UpdateAsync(default, default!, default).ReturnsForAnyArgs(rejected);
        await pages.OpenAsync<HoldProductPicker>(new() { ["WallId"] = wall, ["HoldId"] = hold, ["ProductId"] = (Guid?)Shared.Id });

        await pages.PressAsync("Edit product");
        await pages.PressAsync("Save");

        await pages.Products.Received(1).UpdateAsync(Shared.Id, "Crimp", "https://shared.example/");
    }

    [Fact]
    public async Task AMountTheProductNoLongerTakes_IsDroppedFromTheHold_AndSaid()
    {
        var pages = new ProductPages();
        var (wall, hold) = (Guid.NewGuid(), Guid.NewGuid());
        var both = Shared with { Mounts = HoldMounts.Screw | HoldMounts.Bolt };
        // The picker reads, then the dialog (nothing for it: it is closed by hand here), then the picker again.
        pages.Walls.GetAsync(wall, Shared.Id).Returns(both, default(HoldProductView), both with { Mounts = HoldMounts.Bolt });
        (Guid? Member, HoldMounts? Mount)? placed = null;
        var renderer = await pages.OpenAsync<HoldProductPicker>(new()
        {
            ["WallId"] = wall,
            ["HoldId"] = hold,
            ["ProductId"] = (Guid?)Shared.Id,
            ["Mount"] = (HoldMounts?)HoldMounts.Screw,
            ["OnPlaced"] = EventCallback.Factory.Create<(Guid? Member, HoldMounts? Mount)>(this, p => placed = p),
        });
        await pages.PressAsync("Open product data");
        var dialog = Assert.Single(pages.Components.Made.OfType<WallProductDialog>());

        await renderer.Dispatcher.InvokeAsync(() => dialog.OnClose.InvokeAsync(true));

        Assert.Equal((null, null), placed);
        Assert.Contains("no longer possible", (await renderer.ReadAsync()).Html);
    }

    [Fact]
    public async Task TheAdminsForm_SavesEverythingInOneCall_WithTheVersionItRead()
    {
        var pages = new ProductPages();
        await pages.OpenAsync<SharedProductDialog>(new() { ["Product"] = Shared });

        await pages.TypeAsync("Crimp", "Renamed");
        await pages.PressAsync("Save");

        await pages.Admin.Received(1).UpdateSharedAsync(
            Shared.Id,
            Arg.Is<SharedProductEdit>(e => e.Name.Value == "Renamed" && e.Read == SharedProductVersion.Of(Shared)),
            0);
        await pages.Products.DidNotReceiveWithAnyArgs().UpdateAsync(default, default!, default);
        await pages.Products.DidNotReceiveWithAnyArgs().SetImageAsync(default, default);
    }

    [Fact]
    public async Task ARefusedAdminsSave_ShowsTheProductAsItIsNow()
    {
        var pages = new ProductPages();
        pages.Admin.UpdateSharedAsync(default, default!, default).ThrowsAsyncForAnyArgs(new SharedProductChangedException());
        pages.Products.GetAsync(Shared.Id).Returns(Shared with { Name = "Their name" });
        var renderer = await pages.OpenAsync<SharedProductDialog>(new() { ["Product"] = Shared });

        await pages.TypeAsync("Crimp", "Mine");
        await pages.PressAsync("Save");

        var page = await renderer.ReadAsync();
        Assert.Contains("Somebody else changed this product", page.Html);
        Assert.NotNull(page.Find("change", e => e["value"] == "Their name"));
    }

    [Fact]
    public async Task WhileAPictureUploads_ItCannotBeSaved_AndSaysSo()
    {
        var pages = new ProductPages();
        var renderer = await pages.OpenAsync<ProductForm>(new()
        {
            ["Draft"] = ProductDraft.From(Shared),
            ["OnSave"] = EventCallback.Factory.Create(this, () => { }),
        });
        var input = Assert.Single(pages.Components.Made.OfType<SafeInputFile>());
        var pipe = new Pipe();
        var file = Substitute.For<IBrowserFile>();
        file.OpenReadStream(default, default).ReturnsForAnyArgs(pipe.Reader.AsStream());

        var upload = renderer.Dispatcher.InvokeAsync(() => input.OnChange.InvokeAsync(new InputFileChangeEventArgs([file])));

        var during = await renderer.ReadAsync();
        Assert.True(during.Button("Save")!.Attributes.ContainsKey("disabled"));
        Assert.Contains("Uploading the picture", during.Html);
        await pipe.Writer.CompleteAsync();
        await upload;
        var after = await renderer.ReadAsync();
        Assert.False(after.Button("Save")!.Attributes.ContainsKey("disabled"));
    }
}
