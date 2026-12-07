// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.State;

/// <summary>Small page rules of the boulder page and its full editor, kept out of the components so they can be tested.</summary>
public static class BoulderReviseRules
{
    /// <summary>
    /// Whether the Now / Then pills are offered: only for a boulder that needs a look (flagged for review, or historic
    /// after a wall rebuild), and while "Then" is up so it can be left. Needs an older state to show at all.
    /// </summary>
    /// <param name="hasThen">The boulder has an older state to show.</param>
    /// <param name="needsReview">The boulder is flagged for review.</param>
    /// <param name="isHistoric">The boulder is historic.</param>
    /// <param name="showingThen">The "Then" view is currently up.</param>
    /// <returns>Whether to render the pills.</returns>
    public static bool OfferGenerationToggle(bool hasThen, bool needsReview, bool isHistoric, bool showingThen) =>
        hasThen && (needsReview || isHistoric || showingThen);

    /// <summary>
    /// Whether a save from the full editor replaces the boulder's holds. A draft or historic boulder always does; a live
    /// one only when its holds were edited. A review alone does not: a boulder may keep a hold that maps to no current
    /// hold (it is not pre-selected), and a name or grade fix must never drop it.
    /// </summary>
    /// <param name="isDraft">The boulder is a draft.</param>
    /// <param name="isHistoric">The boulder is historic.</param>
    /// <param name="holdsEdited">The selection differs from the pre-selection.</param>
    /// <returns>Whether holds are sent.</returns>
    public static bool ReplacesHolds(bool isDraft, bool isHistoric, bool holdsEdited) =>
        isDraft || isHistoric || holdsEdited;

    /// <summary>
    /// Whether a save from the editor opened as a review signs the boulder off on its own: when the holds are not
    /// replaced (a hold save already clears the mark), the save keeps the holds and the review is confirmed after it.
    /// Never for an archived boulder: a confirm refuses it (it comes back through a revision), so the metadata save
    /// stands on its own and the mark stays.
    /// </summary>
    /// <param name="reviewConfirmed">The editor was opened as a review.</param>
    /// <param name="replacesHolds">The save replaces the holds (<see cref="ReplacesHolds"/>).</param>
    /// <param name="isArchived">The boulder is archived.</param>
    /// <returns>Whether to confirm the review after a metadata-only save.</returns>
    public static bool ConfirmsReviewAfterSave(bool reviewConfirmed, bool replacesHolds, bool isArchived) =>
        reviewConfirmed && !replacesHolds && !isArchived;

    /// <summary>
    /// Whether the boulder page shows the plain "marked for review" notice: marked, but no hold of the boulder moved in
    /// the current update (that has its own notice), and never on a share link.
    /// </summary>
    /// <param name="needsReview">The boulder is marked for review.</param>
    /// <param name="moves">The moved or not-found holds of its current update.</param>
    /// <param name="shareToken">The share link's token, when viewed through one.</param>
    /// <returns>Whether to show the plain notice.</returns>
    public static bool ShowsPlainReviewNotice(bool needsReview, int moves, string? shareToken) =>
        needsReview && moves == 0 && string.IsNullOrEmpty(shareToken);
}
