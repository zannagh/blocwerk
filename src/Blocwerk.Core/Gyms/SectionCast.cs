// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Gyms;

/// <summary>The people of a gym's sections as one reader sees them. What is not the reader's own leaves here with a name and no account.</summary>
/// <param name="cast">Everybody around, as shown to the reader.</param>
/// <param name="readerId">The reader.</param>
public sealed class SectionCast(GuestCast cast, Guid readerId)
{
    /// <summary>Gets whose comments the reader is shown at all: their own, and of everybody who has a name here.</summary>
    public Guid[] Authors { get; } = [readerId, GhostUser.Id, .. cast.Named, .. cast.MadeUp];

    /// <summary>Gets whose clips the reader is shown: their own, and of who shares their info (<see cref="SectionNames.ShowsClipsOfWhoDoesNotShare"/>).</summary>
    public Guid[] Uploaders { get; } = [readerId, .. cast.Named, .. SectionNames.ShowsClipsOfWhoDoesNotShare ? cast.MadeUp : []];

    /// <summary>The comment as the reader may see it: their own untouched, any other without its account.</summary>
    /// <param name="comment">A comment that is not tracked, by one of <see cref="Authors"/>.</param>
    public void Show(BoulderComment comment)
    {
        if (comment.UserId == readerId || GhostUser.Is(comment.UserId))
        {
            return;
        }

        var identity = Of(comment.UserId);
        comment.Text = cast.Clean(comment.Text, identity);
        comment.User = new User { Id = Guid.Empty, Identifier = string.Empty, DisplayName = identity.Name };
        comment.UserId = Guid.Empty;
        comment.ClientRequestId = null;
    }

    /// <summary>The clip as the reader may see it.</summary>
    /// <param name="clip">A clip by one of <see cref="Uploaders"/>.</param>
    /// <returns>Their own under their name, any other without its account. Always without the preview's hash: by hash a
    /// preview goes to the people of a wall, and a section has none, so the page asks by the clip's id.</returns>
    public BetaVideoInfo Show(BetaVideoInfo clip)
    {
        var shown = clip with
        {
            ThumbnailSha = null,
            UnconvertedForUploader = clip.EncodingStatus == BetaVideoEncodingStatus.Failed && !clip.OnlyForUploader,
        };
        return clip.UploadedByUserId == readerId || GhostUser.Is(clip.UploadedByUserId)
            ? shown
            : shown with { UploadedByUserId = Guid.Empty, UploaderName = Of(clip.UploadedByUserId).Name };
    }

    // Closed for whoever is not shown: a caller that forgot to ask for the authors gets no name and no text.
    private GuestIdentity Of(Guid userId) =>
        cast.Of(userId) ?? throw new InvalidOperationException("This person is not shown to the reader.");
}
