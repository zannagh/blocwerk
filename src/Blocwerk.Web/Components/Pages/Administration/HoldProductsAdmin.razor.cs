// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Administration;

/// <summary>The app admins' page for the shared hold products (see the markup's header).</summary>
public partial class HoldProductsAdmin
{
    private IReadOnlyList<HoldManufacturerView> manufacturers = [];
    private IReadOnlyList<(HoldManufacturerView A, HoldManufacturerView B)> duplicates = [];
    private IReadOnlyList<HoldProductView> products = [];
    private IReadOnlyList<HoldProductReview> queue = [];
    private Guid? openManufacturer;
    private int refusedRenames;
    private int reads;
    private bool busy;
    private string? message;

    [Inject]
    private IHoldProductService Products { get; set; } = default!;

    [Inject]
    private IHoldProductAdminService Admin { get; set; } = default!;

    [Inject]
    private ILogger<HoldProductsAdmin> Logger { get; set; } = default!;

    protected override Task OnInitializedAsync() => ReloadAsync();

    private async Task ReloadAsync()
    {
        manufacturers = await Products.ListManufacturersAsync();
        duplicates = await Admin.LikelyDuplicatesAsync();
        queue = await Admin.ApprovalQueueAsync();
        products = openManufacturer is { } id ? await Products.ListProductsAsync(id) : [];
        reads++;
    }

    private async Task ShowProductsAsync(HoldManufacturerView m)
    {
        openManufacturer = openManufacturer == m.Id ? null : m.Id;
        products = openManufacturer is { } id ? await Products.ListProductsAsync(id) : [];
    }

    private Task RenameAsync(HoldManufacturerView m, string? name) =>
        RunAsync(async () =>
        {
            await Admin.RenameManufacturerAsync(m.Id, name ?? string.Empty);
            return $"Renamed to {name?.Trim()}.";
        });

    private IReadOnlyList<(Guid Id, string Name)> OthersThan(Guid id) =>
        [.. manufacturers.Where(m => m.Id != id).Select(m => (m.Id, m.Name))];

    private Task MergeManufacturersAsync(HoldManufacturerView from, HoldMergeRequest request) =>
        RunAsync(async () =>
        {
            var into = manufacturers.FirstOrDefault(m => m.Id == request.Into)?.Name ?? "the other manufacturer";
            var moved = await Admin.MergeManufacturersAsync(from.Id, request.Into, request.ConfirmedLosses, request.Seen);
            return $"{from.Name} is now {into}; {moved} holds moved to a product of it.";
        });

    private Task MergeProductsAsync((HoldProductView From, HoldProductView Into, HoldMergeRequest Request) pair) =>
        RunAsync(async () =>
        {
            var moved = await Admin.MergeProductsAsync(pair.From.Id, pair.Into.Id, pair.Request.Take, pair.Request.ConfirmedLosses, pair.Request.Seen);
            return $"{pair.From.Name} is now {pair.Into.Name}; {moved} holds moved.";
        });

    private Task ApproveAsync(HoldProductReview r) =>
        RunAsync(async () =>
        {
            await Admin.ApproveAsync(r.Product.Id, r.Version);
            return $"{r.Product.Manufacturer} · {r.Product.Name}: approved, shared everywhere.";
        });

    private Task RejectAsync(HoldProductReview r) =>
        RunAsync(async () =>
        {
            await Admin.RejectAsync(r.Product.Id, r.Version);
            return $"{r.Product.Manufacturer} · {r.Product.Name}: rejected.";
        });

    private async Task RunAsync(Func<Task<string>> change)
    {
        busy = true;
        try
        {
            message = await change();
        }
        // The picker shows what changed and asks again.
        catch (Exception ex) when (ex is not OperationCanceledException and not HoldMergeChangedException)
        {
            message = ActionErrorText.Sentence(ex, Logger, "That did not work. Reload the page and try again.");

            // A refused rename shows the stored name again: the name inputs are keyed on this count.
            refusedRenames++;
        }
        finally
        {
            busy = false;
        }

        await ReloadAsync();
    }
}
