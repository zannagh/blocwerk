// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Blocwerk.Core.Data;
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
        return new SectionCast(visit.Meet(await GuestPeopleQueries.LoadSectionAsync(db, sectionId, readerId, ct)), readerId);
    }
}
