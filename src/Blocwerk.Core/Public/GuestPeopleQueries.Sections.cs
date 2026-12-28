// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>The people of a gym's sections, where nobody is a member.</summary>
public static partial class GuestPeopleQueries
{
    /// <summary>
    /// Reads everybody whose name could stand in a comment there: whoever runs the gym of the section, or added, set, wrote or
    /// uploaded something in any of its sections. Of them only who wrote or uploaded on this boulder can be shown, by the rule of
    /// a public wall but with the consent for gyms (<see cref="Gyms.GymSharingConsent"/>). Who only logged, rated or voted is not in it: a name taken out of a comment would tell that they did.
    /// </summary>
    /// <param name="db">An ordinary context.</param>
    /// <param name="sectionId">The section.</param>
    /// <param name="boulderId">The boulder that is read.</param>
    /// <param name="viewerId">The reader; blocks leave out as for <see cref="LoadAsync"/>.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The people, shown or not.</returns>
    public static Task<IReadOnlyList<GuestPerson>> LoadSectionAsync(
        BlocwerkDbContext db, Guid sectionId, Guid boulderId, Guid viewerId, CancellationToken ct) =>
        WithHiddenAsync(db, () =>
        {
            var gym = db.Walls.IgnoreQueryFilters().Where(w => w.Id == sectionId && w.Kind == WallKind.Section).Select(w => w.GymId);
            var boulders = db.Boulders.IgnoreQueryFilters().Where(b => b.Wall.Kind == WallKind.Section && gym.Contains(b.Wall.GymId));
            var ids = boulders.Select(b => b.Id);

            // Past every filter: whoever the reader blocked must be known here, to be left out or kept under a made-up name.
            var comments = db.BoulderComments.IgnoreQueryFilters();
            var clips = db.BetaVideos.IgnoreQueryFilters();
            var talk = db.GradeDiscussionMessages.IgnoreQueryFilters();
            var here = comments.Where(c => c.BoulderId == boulderId).Select(c => c.UserId)
                .Union(clips.Where(v => v.BoulderId == boulderId).Select(v => v.UploadedByUserId))
                .Union(talk.Where(m => m.BoulderId == boulderId).Select(m => m.UserId));
            var around = db.GymMembers.IgnoreQueryFilters().Where(m => gym.Contains(m.GymId)).Select(m => m.UserId)
                .Union(boulders.Select(b => b.CreatedByUserId))
                .Union(db.BoulderSetters.IgnoreQueryFilters().Where(s => ids.Contains(s.BoulderId)).Select(s => s.UserId))
                .Union(comments.Where(c => ids.Contains(c.BoulderId)).Select(c => c.UserId))
                .Union(clips.Where(v => ids.Contains(v.BoulderId)).Select(v => v.UploadedByUserId))
                .Union(talk.Where(m => ids.Contains(m.BoulderId)).Select(m => m.UserId));
            return PeopleAsync(db, around, here, viewerId, inSection: true, ct);
        });

    /// <summary>Reads one person who left something in a section, by the same rule.</summary>
    /// <param name="db">An ordinary context.</param>
    /// <param name="personId">The person.</param>
    /// <param name="viewerId">The reader.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The person, or null when there is none.</returns>
    public static async Task<GuestPerson?> LoadOneAsync(BlocwerkDbContext db, Guid personId, Guid viewerId, CancellationToken ct) =>
        (await WithHiddenAsync(db, () =>
        {
            var one = db.Users.IgnoreQueryFilters().Where(u => u.Id == personId).Select(u => u.Id);
            return PeopleAsync(db, one, one, viewerId, inSection: true, ct);
        })).SingleOrDefault();
}
