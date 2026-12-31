// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Blocwerk.Core.Data;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Public;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// Whose name somebody reads in a gym's sections. They are open to everybody signed in, who never agreed to know each other, so
/// it is the rule of a public wall: by name only who shares their info, everybody else under a made-up name. For the people
/// who run the gym too. One instance lives as long as the reader's
/// session: comments and clips of a boulder have the same names there, and on another boulder the same person has another one.
/// </summary>
/// <param name="nameParts">Which made-up names are given in the gym.</param>
/// <param name="handoff">Where the names of a page wait for it to go live.</param>
public sealed class SectionNames(GuestNameParts? nameParts = null, SectionNameHandoff? handoff = null)
{
    /// <summary>
    /// Whether the clips of somebody who does not share their info are shown to others in a section, under the made-up name. No, as
    /// on a public wall: a video shows the person. The list, playing, the push and what the account and privacy pages say follow it.
    /// </summary>
    public static readonly bool ShowsClipsOfWhoDoesNotShare = false;

    private readonly ConcurrentDictionary<Guid, GuestVisit> visits = new();

    /// <summary>Gets what gives the made-up names in the gym.</summary>
    internal GuestNameParts NameParts { get; } = nameParts ?? GuestNameParts.OfThisRun;

    /// <summary>Keeps one boulder's names for the live page that follows this one.</summary>
    /// <param name="readerId">The reader.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <returns>The ticket the live page takes them over with, or null where nothing keeps them.</returns>
    public string? HandOff(Guid readerId, Guid boulderId) =>
        handoff?.Keep(readerId, boulderId, visits.GetOrAdd(boulderId, _ => new GuestVisit()));

    /// <summary>What this reader's session remembers of one boulder.</summary>
    /// <param name="boulderId">The boulder.</param>
    /// <returns>The visit.</returns>
    internal GuestVisit VisitOf(Guid boulderId) => visits.GetOrAdd(boulderId, _ => new GuestVisit());

    /// <summary>Takes over the names of the page this one follows, before anything is read.</summary>
    /// <param name="ticket">What <see cref="HandOff"/> answered.</param>
    /// <param name="readerId">The reader.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <returns>Whether they were still there.</returns>
    public bool TakeOver(string ticket, Guid readerId, Guid boulderId)
    {
        if (handoff?.Take(ticket, readerId, boulderId) is not { } visit)
        {
            return false;
        }

        // Joined, never put in its place: who this session has seen by name stays so, and is left out.
        VisitOf(boulderId).Join(visit);
        return true;
    }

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
        var people = await GuestPeopleQueries.LoadSectionAsync(db, sectionId, boulderId, readerId, ct);
        var part = await NameParts.OfAsync(db, sectionId, ct);
        return new SectionCast(visit.Meet(people, part), readerId);
    }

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
