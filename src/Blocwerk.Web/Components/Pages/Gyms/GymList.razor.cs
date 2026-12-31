// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// The gyms half of the browser: the public gyms by name, a search by name and town, and the way to add one, or to suggest it. It reads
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
    private HashSet<Guid> favourites = [];
    private List<GymView> top = [];

    // The newest search: an answer to an older one is dropped, whenever it arrives.
    private int newest;
    private bool readingMore;
    private bool mayAdd;

    [Inject]
    private IGymService Gyms { get; set; } = null!;

    [Inject]
    private IGymPreferenceService Preferences { get; set; } = null!;

    [Inject]
    private ILogger<GymList> Log { get; set; } = null!;

    [Inject]
    private ICurrentUserService CurrentUser { get; set; } = null!;

    // The favourites and the home gym, listed first and so not again below.
    private IReadOnlyList<GymView> Top => top;

    private IReadOnlyList<GymView> Own => own.Where(o => top.All(t => t.Id != o.Id)).ToList();

    // Every match while searching; else the gyms that are not listed above.
    private IReadOnlyList<GymView> Listed =>
        Searching ? gyms ?? [] : (gyms ?? []).Where(g => Own.All(o => o.Id != g.Id) && top.All(t => t.Id != g.Id)).ToList();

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
        await ReadFavouritesAsync();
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
