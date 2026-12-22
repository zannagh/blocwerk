// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using System.Linq.Expressions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Public;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// Whose name somebody reads in a gym's sections. They are open to everybody signed in, who never agreed to know each other, so
/// it is the rule of a public wall: by name only who shares their info, everybody else under a made-up name. For the people
/// who run the gym too. One instance lives as long as the reader's
/// session: comments and clips of a boulder have the same names there, and on another boulder the same person has another one.
/// </summary>
public sealed class SectionNames
{
    /// <summary>
    /// Whether the clips of somebody who does not share their info are shown to others in a section, under the made-up name. No, as
    /// on a public wall: a video shows the person. The list, playing, the push and what the account and privacy pages say follow it.
    /// </summary>
    public static readonly bool ShowsClipsOfWhoDoesNotShare = false;

    private readonly ConcurrentDictionary<Guid, GuestVisit> visits = new();

    /// <summary>The people of the section that is open on <paramref name="db"/>, as this reader sees them.</summary>
    /// <param name="db">The caller's context, with a section open.</param>
    /// <param name="boulderId">The boulder that is read.</param>
    /// <param name="readerId">The reader.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The people.</returns>
    /// <exception cref="InvalidOperationException">No section is open.</exception>
    public async Task<SectionCast> MeetAsync(BlocwerkDbContext db, Guid boulderId, Guid readerId, CancellationToken ct = default)
    {
        var sectionId = db.OpenSectionId ?? throw new InvalidOperationException("No section is open on this context.");
        var visit = visits.GetOrAdd(boulderId, _ => new GuestVisit());
        return new SectionCast(visit.Meet(await GuestPeopleQueries.LoadSectionAsync(db, sectionId, boulderId, readerId, ct)), readerId);
    }

    /// <summary>The clips a reader may watch in a section: their own, and of others only what is converted.</summary>
    /// <param name="readerId">The reader.</param>
    /// <returns>The condition, for the list and for playing alike.</returns>
    public static Expression<Func<BetaVideo, bool>> WatchedBy(Guid readerId) =>
        v => v.UploadedByUserId == readerId || v.EncodingStatus == BetaVideoEncodingStatus.Ready;

    /// <summary>Whether the reader is shown the comments this person wrote in a section.</summary>
    /// <param name="db">The caller's context.</param>
    /// <param name="authorId">Who wrote them.</param>
    /// <param name="readerId">The reader.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The same answer as <see cref="SectionCast.Authors"/> gives for everybody.</returns>
    public static async Task<bool> ShowsCommentsOfAsync(BlocwerkDbContext db, Guid authorId, Guid readerId, CancellationToken ct = default) =>
        authorId == readerId || GhostUser.Is(authorId)
        || await GuestPeopleQueries.LoadOneAsync(db, authorId, readerId, ct) is { Showing: not GuestShowing.LeftOut };

    /// <summary>Whether the reader is shown the clips this person uploaded in a section.</summary>
    /// <param name="db">The caller's context.</param>
    /// <param name="uploaderId">Who uploaded them.</param>
    /// <param name="readerId">The reader.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The same answer as <see cref="SectionCast.Uploaders"/> gives for everybody.</returns>
    public static async Task<bool> ShowsClipsOfAsync(BlocwerkDbContext db, Guid uploaderId, Guid readerId, CancellationToken ct = default) =>
        uploaderId == readerId
        || (await GuestPeopleQueries.LoadOneAsync(db, uploaderId, readerId, ct))?.Showing switch
        {
            GuestShowing.AsThemselves => true,
            GuestShowing.MadeUp => ShowsClipsOfWhoDoesNotShare,
            _ => false,
        };
}
