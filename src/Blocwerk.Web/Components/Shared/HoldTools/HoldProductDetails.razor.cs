// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;
using Blocwerk.Core.Services.HoldProducts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace Blocwerk.Web.Components.Shared.HoldTools;

/// <summary>Edits a shared hold product (see the markup's header).</summary>
public partial class HoldProductDetails
{
    /// <summary>The biggest file read from the browser; it is scaled down before it is stored.</summary>
    private const long MaxUploadBytes = 15 * 1024 * 1024;

    private string name = string.Empty;
    private string? buyUrl;
    private bool busy;
    private string? error;

    [Inject]
    private IHoldProductService Products { get; set; } = default!;

    /// <summary>The product being edited.</summary>
    [Parameter, EditorRequired]
    public HoldProductView Product { get; set; } = default!;

    /// <summary>The product as saved.</summary>
    [Parameter]
    public EventCallback<HoldProductView> OnSaved { get; set; }

    protected override void OnParametersSet()
    {
        name = Product.Name;
        buyUrl = Product.BuyUrl;
    }

    private Task SaveAsync() => RunAsync(() => Products.UpdateAsync(Product.Id, name, buyUrl));

    private Task RemovePictureAsync() => RunAsync(() => Products.SetImageAsync(Product.Id, null));

    private Task UploadAsync(InputFileChangeEventArgs e) => RunAsync(async () =>
    {
        if (e.File.Size > MaxUploadBytes)
        {
            throw new InvalidOperationException("That file is larger than 15 MB.");
        }

        await using var stream = e.File.OpenReadStream(MaxUploadBytes);
        using var buffer = new MemoryStream((int)e.File.Size);
        await stream.CopyToAsync(buffer);
        var (scaled, _) = AvatarImageEncoder.Scale(buffer.ToArray());
        return await Products.SetImageAsync(Product.Id, scaled);
    });

    private async Task RunAsync(Func<Task<HoldProductView>> change)
    {
        busy = true;
        error = null;
        try
        {
            await OnSaved.InvokeAsync(await change());
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException)
        {
            error = ex is UnauthorizedAccessException ? "You can't edit this product." : ex.Message;
        }
        finally
        {
            busy = false;
        }
    }
}
