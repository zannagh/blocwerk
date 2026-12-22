// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Access;

/// <summary>
/// Who may have a clip, by what is known about its file. A phone writes into a video where it was filmed, and the person
/// uploading it does not know. So a file (and its preview) goes to a stranger only once
/// <see cref="BetaVideo.MetadataRemovedAt"/> says it is clean, and to the wall's members with one exception
/// (<see cref="WithFileFor"/>); that a clip is Ready does not say so, since clips from
/// before the cleaning are Ready too. The lists follow the same rules, so none shows a clip that then does not open.
/// </summary>
public static class BetaVideoGrants
{
    /// <summary>The clips somebody who is no member may have, file, preview and mention: converted, and known to be clean.</summary>
    /// <param name="videos">The clips to narrow.</param>
    /// <returns>The clips for strangers.</returns>
    public static IQueryable<BetaVideo> ForStrangers(this IQueryable<BetaVideo> videos) =>
        videos.Where(v => v.EncodingStatus == BetaVideoEncodingStatus.Ready && v.MetadataRemovedAt != null);

    /// <summary>
    /// The clips whose file and preview a member may have: the clean ones, their own, and the ones from before the cleaning
    /// that nobody has tried to clean yet (<see cref="BetaVideo.MembersKeepUncleaned"/>).
    /// </summary>
    /// <param name="videos">The clips to narrow; the wall is checked by the caller.</param>
    /// <param name="memberId">The member, or null on a tablet: it hangs in a room for everybody, so it gets clean files only.</param>
    /// <returns>The clips whose bytes they may have.</returns>
    public static IQueryable<BetaVideo> WithFileFor(this IQueryable<BetaVideo> videos, Guid? memberId) =>
        videos.Where(v => v.MetadataRemovedAt != null
            || (memberId != null && (v.MembersKeepUncleaned || v.UploadedByUserId == memberId)));

    /// <summary>
    /// The clips somebody gets in a gym's section, file, preview and mention: their own, and of others what a stranger may
    /// have. Nobody is a member there, so an old clip that members keep is no exception, and neither are the people who run the gym.
    /// </summary>
    /// <param name="videos">The clips to narrow; the section is checked by the caller, which no tablet passes.</param>
    /// <param name="readerId">The reader.</param>
    /// <returns>The clips for the reader.</returns>
    public static IQueryable<BetaVideo> InSectionFor(this IQueryable<BetaVideo> videos, Guid readerId) =>
        videos.Where(v => v.UploadedByUserId == readerId
            || (v.EncodingStatus == BetaVideoEncodingStatus.Ready && v.MetadataRemovedAt != null));

    /// <summary>The clips a member sees listed: those of <see cref="WithFileFor"/>, and the ones still being converted, which a list shows as such.</summary>
    /// <param name="videos">The clips to narrow; the wall is checked by the caller.</param>
    /// <param name="memberId">The member, or null on a tablet.</param>
    /// <returns>The clips to list.</returns>
    public static IQueryable<BetaVideo> ListedFor(this IQueryable<BetaVideo> videos, Guid? memberId) =>
        videos.Where(v => v.MetadataRemovedAt != null
            || (memberId != null && (v.MembersKeepUncleaned || v.UploadedByUserId == memberId))
            || v.EncodingStatus == BetaVideoEncodingStatus.Pending
            || v.EncodingStatus == BetaVideoEncodingStatus.Processing);
}
