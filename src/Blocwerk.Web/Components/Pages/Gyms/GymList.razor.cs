// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// The gyms half of the browser: the public gyms by name, a search by name and town, and the way to add one. It reads
/// through <see cref="IGymService"/> only, so a hidden gym is never listed.
/// </summary>
public partial class GymList
{
    private List<GymView>? gyms;
    private int? nextPage;
    private string name = string.Empty;
    private string town = string.Empty;
    private string? error;

    /// <summary>Gets or sets <c>?show=gyms</c>: the gyms were chosen on purpose, so the page stays whatever was chosen before.</summary>
    [SupplyParameterFromQuery(Name = "show")]
    public string? Show { get; set; }

    [Inject]
    private IGymService Gyms { get; set; } = null!;

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    [Inject]
    private IJSRuntime JS { get; set; } = null!;

    private bool Searching => name.Trim().Length >= 2;

    protected override async Task OnInitializedAsync()
    {
        // The menu entry leads here; somebody who chose the home walls last returns to them.
        if (Show != WallBrowse.Gyms && await WallBrowse.ReadAsync(JS) == WallBrowse.Home)
        {
            Navigation.NavigateTo(WallBrowse.HomeWallsHref, replace: true);
            return;
        }

        await WallBrowse.RememberAsync(JS, WallBrowse.Gyms);
        await ReadAsync(() => LoadAsync(0));
    }

    private Task SearchAsync() => ReadAsync(async () =>
    {
        if (!Searching)
        {
            await LoadAsync(0);
            return;
        }

        (gyms, nextPage) = ((await Gyms.SearchAsync(name, town)).ToList(), null);
    });

    private Task MoreAsync() => ReadAsync(() => LoadAsync(nextPage ?? 0));

    private async Task LoadAsync(int page)
    {
        var read = await Gyms.ListAsync(page, GymService.MaxPageSize);
        gyms = page == 0 ? read.Gyms.ToList() : [.. gyms ?? [], .. read.Gyms];
        nextPage = read.NextPage;
    }

    // A suspended account is refused by the service; it reads that, not an empty list.
    private async Task ReadAsync(Func<Task> read)
    {
        try
        {
            error = null;
            await read();
        }
        catch (UnauthorizedAccessException)
        {
            (gyms, error) = ([], "This account can't use gyms.");
        }
    }
}
