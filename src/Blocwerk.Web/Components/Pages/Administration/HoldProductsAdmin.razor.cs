// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.HoldProducts;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Administration;

/// <summary>The app admins' page for the shared hold products (see the markup's header).</summary>
public partial class HoldProductsAdmin
{
    private IReadOnlyList<HoldManufacturerView> manufacturers = [];
    private IReadOnlyList<(HoldManufacturerView A, HoldManufacturerView B)> duplicates = [];
    private IReadOnlyList<HoldProductView> products = [];
    private Guid? openManufacturer;
    private bool busy;
    private string? message;

    [Inject]
    private IHoldProductService Products { get; set; } = default!;

    [Inject]
    private IHoldProductAdminService Admin { get; set; } = default!;

    protected override Task OnInitializedAsync() => ReloadAsync();

    private async Task ReloadAsync()
    {
        manufacturers = await Products.ListManufacturersAsync();
        duplicates = await Admin.LikelyDuplicatesAsync();
        products = openManufacturer is { } id ? await Products.ListProductsAsync(id) : [];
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

    private Task MergeManufacturersAsync(HoldManufacturerView from, HoldManufacturerView into) =>
        RunAsync(async () =>
        {
            var moved = await Admin.MergeManufacturersAsync(from.Id, into.Id);
            return $"{from.Name} is now {into.Name}; {moved} holds moved to a product of it.";
        });

    private Task MergeInto(HoldManufacturerView from, string? intoId) =>
        Guid.TryParse(intoId, out var id) && manufacturers.FirstOrDefault(m => m.Id == id) is { } into
            ? MergeManufacturersAsync(from, into)
            : Task.CompletedTask;

    private Task MergeProductsAsync((HoldProductView From, HoldProductView Into) pair) =>
        RunAsync(async () =>
        {
            var moved = await Admin.MergeProductsAsync(pair.From.Id, pair.Into.Id);
            return $"{pair.From.Name} is now {pair.Into.Name}; {moved} holds moved.";
        });

    private async Task RunAsync(Func<Task<string>> change)
    {
        busy = true;
        try
        {
            message = await change();
        }
        catch (InvalidOperationException ex)
        {
            message = ex.Message;
        }
        finally
        {
            busy = false;
        }

        await ReloadAsync();
    }
}
