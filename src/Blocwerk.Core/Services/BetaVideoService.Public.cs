// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>Who may read a clip's bytes and poster: members, share links, and visitors by the uploader's consent.</summary>
public partial class BetaVideoService
{
    /// <summary>
    /// Reads a clip for this caller: as a member or by the share token (<see cref="AccessibleVideos"/>), and only when
    /// that found nothing, or nobody is signed in, as a visitor of a public wall, who may have a clip only while its
    /// uploader allows sharing their info (<see cref="Blocwerk.Core.Public.PublicVideoAccess"/>). A member pays nothing
    /// for the visitor path: it is not asked unless the member path refused. Nobody signed in and no token is refused as
    /// before, unless the clip is one a visitor may have. The member query never runs without a user: an empty user id
    /// would open it.
    /// </summary>
    /// <typeparam name="T">What is read of the clip.</typeparam>
    /// <param name="db">The context of the read.</param>
    /// <param name="videoId">The clip.</param>
    /// <param name="shareToken">The share token, if any.</param>
    /// <param name="read">Reads from the clips the caller may have.</param>
    /// <returns>What was read, and whether it was read as a visitor.</returns>
    private async Task<(T? Value, bool ForVisitor)> ReadAsync<T>(
        BlocwerkDbContext db, Guid videoId, string? shareToken, Func<IQueryable<BetaVideo>, Task<T?>> read)
        where T : class
    {
        var anonymous = false;
        shareToken = await UsableTokenAsync(db, shareToken);
        db.CurrentUserId = Guid.Empty;
        if (string.IsNullOrEmpty(shareToken))
        {
            try
            {
                db.CurrentUserId = (await currentUserService.GetCurrentUserAsync()).Id;
            }
            catch (UnauthorizedAccessException) when (publicAccess is not null)
            {
                anonymous = true;
            }
        }

        if (!anonymous
            && (await read(AccessibleVideos(db, videoId, shareToken))
                ?? (await SectionVideoAsync(db, videoId) is { } inSection ? await read(inSection) : null)) is { } granted)
        {
            return (granted, false);
        }

        // Whoever is signed in is known here; their blocks hold on the visitor path too.
        Guid? viewer = db.CurrentUserId == Guid.Empty ? null : db.CurrentUserId;
        if (publicAccess is not null && await publicAccess.MayWatchAsync(videoId, viewer))
        {
            db.CurrentUserId = Guid.Empty;
            return (await read(db.BetaVideos.AsNoTracking().Where(v => v.Id == videoId)), true);
        }

        return anonymous ? throw new UnauthorizedAccessException() : (null, false);
    }

    // The clip of a section, or null. Exactly the clips the list shows can be played: one that is listed under a made-up name
    // and does not play for whoever blocked its author would tell whose it is.
    private async Task<IQueryable<BetaVideo>?> SectionVideoAsync(BlocwerkDbContext db, Guid videoId)
    {
        var clip = db.BetaVideos.IgnoreQueryFilters([BlocwerkDbContext.BlockedFilter]).AsNoTracking().Where(v => v.Id == videoId);
        var reader = db.CurrentUserId;
        if (await clip.Select(v => new { v.BoulderId, v.UploadedByUserId }).FirstOrDefaultAsync() is not { } found
            || !await GymClimberAccess.OpenForBoulderAsync(db, found.BoulderId, reader, Enums.SectionAccess.Read))
        {
            return null;
        }

        // Asked for every piece of a clip: about this one uploader, and without a name.
        return await Gyms.SectionNames.IsShownAsync(db, found.UploadedByUserId, reader) ? clip.Where(Gyms.SectionNames.WatchedBy(reader)) : clip.Where(v => false);
    }

    /// <summary>
    /// The share token, unless it is the link of a public wall: that opens no clip, since a clip shows and names who
    /// uploaded it (<see cref="PublicWalls.IsLinkOfAsync"/>). The caller is then judged without it, so a member keeps the
    /// clips on a shared page and a visitor gets those of people who share.
    /// </summary>
    private static async Task<string?> UsableTokenAsync(BlocwerkDbContext db, string? shareToken) =>
        string.IsNullOrEmpty(shareToken) || await PublicWalls.IsLinkOfAsync(db, shareToken) ? null : shareToken;

    private async Task<List<BetaVideoInfo>> GetVideosOfMemberAsync(Guid boulderId)
    {
        try
        {
            return await GetVideosAsync(boulderId);
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
    }
}
