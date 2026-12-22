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
    /// Reads everybody who runs the gym of a section or left something in any of its sections. Whoever did is shown there by
    /// the same rule as a member of a public wall: by name only when they share their info.
    /// </summary>
    /// <param name="db">An ordinary context.</param>
    /// <param name="sectionId">The section.</param>
    /// <param name="viewerId">The reader; blocks leave out as for <see cref="LoadAsync"/>.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The people, shown or not.</returns>
    public static Task<IReadOnlyList<GuestPerson>> LoadSectionAsync(BlocwerkDbContext db, Guid sectionId, Guid viewerId, CancellationToken ct) =>
        WithHiddenAsync(db, () =>
        {
            var gym = db.Walls.IgnoreQueryFilters().Where(w => w.Id == sectionId && w.Kind == WallKind.Section).Select(w => w.GymId);
            var boulders = db.Boulders.IgnoreQueryFilters().Where(b => b.Wall.Kind == WallKind.Section && gym.Contains(b.Wall.GymId));
            var ids = boulders.Select(b => b.Id);

            // Past every filter: whoever the reader blocked must be known here, to be left out or kept under a made-up name.
            var around = db.GymMembers.IgnoreQueryFilters().Where(m => gym.Contains(m.GymId)).Select(m => m.UserId)
                .Union(boulders.Select(b => b.CreatedByUserId))
                .Union(db.BoulderComments.IgnoreQueryFilters().Where(c => ids.Contains(c.BoulderId)).Select(c => c.UserId))
                .Union(db.BetaVideos.IgnoreQueryFilters().Where(v => ids.Contains(v.BoulderId)).Select(v => v.UploadedByUserId));
            return PeopleAsync(db, around, around, viewerId, ct);
        });
}
