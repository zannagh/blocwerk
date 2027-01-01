// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Web.Components.Shared.HoldProducts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace Blocwerk.Web.Components.Shared.HoldTools;

/// <summary>Edits a shared hold product (see the markup's header).</summary>
public partial class HoldProductDetails
{
    /// <summary>The biggest file read from the browser; it is scaled down before it is stored.</summary>
    private const long MaxUploadBytes = 15 * 1024 * 1024;

    private readonly string idPrefix = $"hpd-{Guid.NewGuid():N}";
    private readonly HoldProductDraft draft = new();
    private bool busy;
    private string? error;
    private DiscardGuard guard = default!;

    [Inject]
    private IHoldProductService Products { get; set; } = default!;

    [Inject]
    private ILogger<HoldProductDetails> Logger { get; set; } = default!;

    /// <summary>The product being edited.</summary>
    [Parameter, EditorRequired]
    public HoldProductView Product { get; set; } = default!;

    /// <summary>The product as saved.</summary>
    [Parameter]
    public EventCallback<HoldProductView> OnSaved { get; set; }

    /// <summary>Cancel was pressed.</summary>
    [Parameter]
    public EventCallback OnCancel { get; set; }

    /// <summary>True when the form may go: nothing is being saved, and there is no typed input or it may be thrown away.</summary>
    public async Task<bool> MayCloseAsync() => !busy && await guard.AskAsync();

    // Only when another product is shown: copying on every render threw away what was being typed (HoldProductDraft).
    protected override void OnParametersSet() => draft.Load(Product);

    private Task SaveAsync() => RunAsync(() => Products.UpdateAsync(Product.Id, draft.Name, draft.BuyUrl));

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
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            error = ex is UnauthorizedAccessException
                ? "You can't edit this product."
                : ActionErrorText.Sentence(ex, Logger, "The product could not be saved. Try again.");
        }
        finally
        {
            busy = false;
        }
    }
}
