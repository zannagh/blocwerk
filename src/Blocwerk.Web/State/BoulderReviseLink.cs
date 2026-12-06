// <copyright file="BoulderReviseLink.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Web.State;

/// <summary>Where the boulder page's pencil opens the editor.</summary>
public static class BoulderReviseLink
{
    /// <summary>
    /// The full editor; for a boulder marked for review it opens as a review, so saving it unchanged signs the boulder
    /// off (a plain edit with unchanged holds is a metadata-only save and leaves the mark).
    /// </summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="needsReview">The boulder is marked for review.</param>
    /// <returns>The editor's address.</returns>
    public static string For(Guid wallId, Guid boulderId, bool needsReview) =>
        $"/walls/{wallId}/boulders/{boulderId}/revise{(needsReview ? "?review=true" : string.Empty)}";
}
