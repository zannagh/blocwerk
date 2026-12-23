// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// The gyms half of the browser: the public gyms by name, a search by name and town, and for app admins the way to add one. It reads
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

    // The newest search: an answer to an older one is dropped, whenever it arrives.
    private int newest;
    private bool readingMore;
    private bool mayAdd;

    [Inject]
    private IGymService Gyms { get; set; } = null!;

    // Every match while searching; else the gyms that are not listed as the reader's own above.
    private IReadOnlyList<GymView> Listed => Searching ? gyms ?? [] : (gyms ?? []).Where(g => own.All(o => o.Id != g.Id)).ToList();

    private bool Searching => name.Trim().Length >= 2;

    private bool TownAlone => !Searching && town.Trim().Length > 0;

    /// <summary>Reads what is typed now: the matches, or the first page while no name is given.</summary>
    internal Task SearchAsync()
    {
        var request = ++newest;
        return ReadAsync(async () =>
        {
            if (!Searching)
            {
                await LoadAsync(0, request);
                return;
            }

            var found = await Gyms.SearchAsync(name, town);
            if (request == newest)
            {
                (gyms, nextPage) = (found.ToList(), null);
            }
        });
    }

    /// <summary>Adds the next page; a second tap while it is read does nothing.</summary>
    internal async Task MoreAsync()
    {
        if (readingMore || nextPage is not { } page)
        {
            return;
        }

        readingMore = true;
        await ReadAsync(() => LoadAsync(page, newest));
        readingMore = false;
    }

    protected override Task OnInitializedAsync() => ReadAsync(async () =>
    {
        // Asked first: what was typed before the page was live is searched for meanwhile, and that answer stays.
        var request = newest;
        mayAdd = await Gyms.MayAddAsync();
        own = await Gyms.MineAsync();
        await LoadAsync(0, request);
    });

    private async Task LoadAsync(int page, int request)
    {
        var read = await Gyms.ListAsync(page, GymService.MaxPageSize);
        if (request != newest)
        {
            return;
        }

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
