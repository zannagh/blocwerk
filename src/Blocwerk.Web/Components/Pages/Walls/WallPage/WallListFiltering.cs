// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Pages.Walls.WallPage;

/// <summary>
/// The rows of the boulder list and of its archive, filtered and ordered. Both are read several times per drawing
/// (empty-check, count, loop) and the page draws on every unrelated change, while the chain parses grades per item: so they
/// are worked out again only when the items (always reassigned, never mutated) or a choice changes.
/// </summary>
/// <param name="matchesBrowse">Whether a row stays in the list the URL names.</param>
/// <param name="hasRow">Whether a boulder is a row of its own (a variant is not).</param>
/// <param name="familyOf">The family a row shows.</param>
/// <param name="anyMember">Whether a row's family has a member that passes.</param>
public sealed class WallListFiltering(
    Func<BoulderListItem, bool> matchesBrowse,
    Func<BoulderListItem, bool> hasRow,
    Func<BoulderListItem, BoulderFamilyRow> familyOf,
    Func<BoulderListItem, Func<BoulderListItem, bool>, bool> anyMember)
{
    private List<BoulderListItem>? active;
    private List<BoulderListItem>? archived;
    private object? itemsRef;
    private (WallListFilter, Guid, BoulderBrowse) key;

    public List<BoulderListItem> Active(List<BoulderListItem> items, BoulderListState choice, Guid userId, BoulderBrowse browsing)
    {
        Ensure(items, choice, userId, browsing);
        return active!;
    }

    public List<BoulderListItem> Archived(List<BoulderListItem> items, BoulderListState choice, Guid userId, BoulderBrowse browsing)
    {
        Ensure(items, choice, userId, browsing);
        return archived!;
    }

    private void Ensure(List<BoulderListItem> items, BoulderListState choice, Guid userId, BoulderBrowse browsing)
    {
        var now = (choice.Snapshot(), userId, browsing);
        if (active is not null && archived is not null && ReferenceEquals(itemsRef, items) && now.Equals(key))
        {
            return;
        }

        itemsRef = items;
        key = now;

        // Historic boulders always sink to the bottom of the active list; OrderBy is a stable
        // sort in LINQ-to-objects, so the chosen sort order is preserved within each group.
        active = Sort(Filter(items.Where(i => !i.Boulder.IsArchived && hasRow(i)), choice, userId), choice.Sort)
            .OrderBy(i => i.Boulder.IsHistoric)
            .ToList();
        archived = ArchiveOrder.LatestFirst(
            Sort(Filter(items.Where(i => i.Boulder.IsArchived && hasRow(i)), choice, userId), choice.Sort),
            i => i.Boulder.ArchivedAt,
            i => i.Boulder.Generation).ToList();
    }

    private IEnumerable<BoulderListItem> Filter(IEnumerable<BoulderListItem> src, BoulderListState choice, Guid userId)
    {
        src = src.Where(matchesBrowse);

        var terms = BoulderListSearch.Terms(choice.SearchText);
        if (terms.Length > 0)
        {
            src = src.Where(i => BoulderListSearch.Matches(i, terms, familyOf(i)));
        }

        src = FilterMarks(src, choice, userId);

        var minScore = BoulderFamilies.LowestOf(choice.GradeMin);
        var maxScore = BoulderFamilies.HighestOf(choice.GradeMax);
        if (minScore.HasValue || maxScore.HasValue)
        {
            src = src.Where(i => BoulderFamilies.MatchesGradeRange(familyOf(i), minScore, maxScore));
        }

        return src;
    }

    // The checked boxes.
    private IEnumerable<BoulderListItem> FilterMarks(IEnumerable<BoulderListItem> src, BoulderListState choice, Guid userId)
    {
        if (choice.Attempted)
        {
            src = src.Where(i => anyMember(i, m => m.AttemptedByMe));
        }

        if (choice.Done)
        {
            src = src.Where(i => anyMember(i, m => m.DoneByMe));
        }

        if (choice.NotDone)
        {
            src = src.Where(i => anyMember(i, m => !m.DoneByMe));
        }

        if (choice.Beta)
        {
            src = src.Where(i => i.HasBetaVideo);
        }

        // The flag a wall update sets when one of the boulder's holds changed; it is independent of
        // IsHistoric, so a boulder can need review without being historic and vice versa.
        if (choice.NeedsReview)
        {
            src = src.Where(i => anyMember(i, m => m.Boulder.NeedsReview));
        }

        if (choice.Favorites)
        {
            src = src.Where(i => anyMember(i, m => m.IsFavorite));
        }

        if (choice.Created)
        {
            src = src.Where(i => userId != Guid.Empty && anyMember(i, m => m.Boulder.CreatedByUserId == userId));
        }

        return src;
    }

    private IEnumerable<BoulderListItem> Sort(IEnumerable<BoulderListItem> src, BoulderSortMode sort) => sort switch
    {
        BoulderSortMode.Newest => src.OrderByDescending(i => i.Boulder.CreatedAt),
        BoulderSortMode.Oldest => src.OrderBy(i => i.Boulder.CreatedAt),
        // Ungraded (score 0) sinks to the bottom of the easy-first order.
        BoulderSortMode.GradeAsc => src.OrderBy(i => familyOf(i).LowestScore is 0 ? int.MaxValue : familyOf(i).LowestScore),
        BoulderSortMode.GradeDesc => src.OrderByDescending(i => familyOf(i).LowestScore),
        BoulderSortMode.Rating => src.OrderByDescending(i => i.AverageRating ?? -1),
        BoulderSortMode.MyAttempts => src.OrderByDescending(i => i.MyAttemptCount),
        _ => src,
    };
}
