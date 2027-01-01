// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Pages.Walls.WallPage;

/// <summary>
/// What the viewer chose above the boulder list (search, filters, order) and what of it is open. Held by the page, so it
/// outlives the list's components, which come and go with the browser's levels.
/// </summary>
public sealed class BoulderListState
{
    public string SearchText { get; set; } = string.Empty;

    public string? GradeMin { get; set; }

    public string? GradeMax { get; set; }

    public bool Attempted { get; set; }

    public bool Done { get; set; }

    public bool NotDone { get; set; }

    public bool Favorites { get; set; }

    public bool Created { get; set; }

    public bool Beta { get; set; }

    public bool NeedsReview { get; set; }

    public BoulderSortMode Sort { get; set; } = BoulderSortMode.Newest;

    /// <summary>
    /// Gets or sets a value indicating whether the filter card is open. A flag rather than a <c>details</c> element, so the
    /// chip can sit in the sticky bar while the body hangs off it. Open, the body is an overlay anchored under the bar, not
    /// a block in the list's flow: a panel in flow that is opened at scroll offset 900 is inserted above the viewport, so
    /// the tap appears to do nothing and the controls are unreachable without losing the reader's place in the list.
    /// </summary>
    public bool FiltersOpen { get; set; }

    public bool SearchOpen { get; private set; }

    /// <summary>Gets or sets a value indicating whether the search field is still to be focused, once it is drawn.</summary>
    public bool FocusSearch { get; set; }

    /// <summary>
    /// Gets the badge of the collapsed filter card: a grade bound and each checked box count once. Sort is an ordering, not
    /// a filter, so it is deliberately left out, and the search has its own chip.
    /// </summary>
    public int ActiveFilterCount
    {
        get
        {
            var count = 0;
            if (!string.IsNullOrEmpty(GradeMin) || !string.IsNullOrEmpty(GradeMax)) { count++; }
            if (Attempted) { count++; }
            if (Done) { count++; }
            if (NotDone) { count++; }
            if (Favorites) { count++; }
            if (Created) { count++; }
            if (Beta) { count++; }
            if (NeedsReview) { count++; }
            return count;
        }
    }

    internal WallListFilter Snapshot() => new(
        SearchText, GradeMin, GradeMax, Attempted, Done, NotDone, Favorites, Created, Beta, NeedsReview, (int)Sort);

    internal void Apply(WallListFilter filter)
    {
        SearchText = filter.SearchText;
        GradeMin = filter.GradeMin;
        GradeMax = filter.GradeMax;
        Attempted = filter.Attempted;
        Done = filter.Done;
        NotDone = filter.NotDone;
        Favorites = filter.Favorites;
        Created = filter.Created;
        Beta = filter.Beta;
        NeedsReview = filter.NeedsReview;
        Sort = Enum.IsDefined((BoulderSortMode)filter.Sort) ? (BoulderSortMode)filter.Sort : BoulderSortMode.Newest;
    }

    // list-search.js has already shown the row and focused the field inside the tap, which is what raises a phone's
    // keyboard (a focus that arrives after the round trip does not); FocusSearch is for everything else.
    public void ToggleSearch()
    {
        if (SearchOpen)
        {
            CloseSearch();
            return;
        }

        SearchOpen = true;
        FocusSearch = true;
    }

    /// <summary>Opens the search field where a remembered page comes back with a search in it.</summary>
    public void ShowKeptSearch() => SearchOpen = !string.IsNullOrEmpty(SearchText);

    public void CloseSearch()
    {
        SearchOpen = false;
        SearchText = string.Empty;
    }
}
