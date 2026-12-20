// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// The gyms half of the browser: the public gyms by name, a search by name and town, and the way to add one. It reads
/// through <see cref="IGymService"/> only, so a hidden gym is never listed.
/// </summary>
public partial class GymList
{
    private List<GymView>? gyms;
    private IReadOnlyList<GymView> own = [];
    private int? nextPage;
    private string name = string.Empty;
    private string town = string.Empty;
    private string? error;

    [Inject]
    private IGymService Gyms { get; set; } = null!;

    private bool Searching => name.Trim().Length >= 2;

    protected override Task OnInitializedAsync() => ReadAsync(async () =>
    {
        own = await Gyms.MineAsync();
        await LoadAsync(0);
    });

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
