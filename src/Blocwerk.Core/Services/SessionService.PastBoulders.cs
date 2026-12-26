// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <content>The boulders of a session added afterwards.</content>
public partial class SessionService
{
    /// <summary>The most boulders one past session takes.</summary>
    public const int MostPastBoulders = 100;

    /// <summary>The refusal of boulders for a session in no gym.</summary>
    public const string BouldersNeedGymMessage = "Only a session in a gym takes boulders.";

    /// <summary>The refusal of a boulder named twice.</summary>
    public const string BoulderTwiceMessage = "Each boulder can only be added once.";

    /// <summary>The refusal of more than <see cref="MostPastBoulders"/>.</summary>
    public const string TooManyBouldersMessage = "A past session takes at most 100 boulders.";

    /// <summary>The refusal of a result that is none of the three.</summary>
    public const string BoulderResultMessage = "A boulder's result must be Attempt, Send or Flash.";

    /// <summary>The refusal of a boulder that is not in an open section of the gym, or did not hang there that day.</summary>
    public const string BoulderNotThereMessage = "A boulder did not hang in this gym on that day.";

    // The picks by the section their boulder stands in: a context has one section open for writing at a time.
    private static async Task<List<IGrouping<Guid, PastSessionBoulder>>> PicksAsync(
        BlocwerkDbContext db, ClimbingSession session, DateOnly day, IReadOnlyList<PastSessionBoulder> boulders)
    {
        if (boulders.Count == 0)
        {
            return [];
        }

        var ids = boulders.Select(b => b.BoulderId).Distinct().ToList();
        var refusal = session.GymId is null ? BouldersNeedGymMessage
            : boulders.Count > MostPastBoulders ? TooManyBouldersMessage
            : ids.Count != boulders.Count ? BoulderTwiceMessage
            : boulders.Any(b => !Enum.IsDefined(b.Type)) ? BoulderResultMessage
            : null;
        if (refusal is not null)
        {
            throw new UserFacingException(refusal);
        }

        var open = db.Walls.IgnoreQueryFilters()
            .Where(w => w.GymId == session.GymId && w.Kind == WallKind.Section && w.IsActive)
            .Select(w => w.Id);
        var there = db.Boulders.IgnoreQueryFilters().Where(b => ids.Contains(b.Id) && open.Contains(b.WallId));
        var sections = await GymDayRules.Hung(there, day, await PersonDay.ZoneOfAsync(db, session.UserId))
            .ToDictionaryAsync(b => b.Id, b => b.WallId);
        return sections.Count == ids.Count
            ? boulders.GroupBy(b => sections[b.BoulderId]).ToList()
            : throw new UserFacingException(BoulderNotThereMessage);
    }

    // Saves a section at a time. Answers the section of each log it made.
    private static async Task<List<Guid>> LogPicksAsync(
        BlocwerkDbContext db, ClimbingSession session, DateOnly day, List<IGrouping<Guid, PastSessionBoulder>> picks)
    {
        var ids = picks.SelectMany(s => s).Select(p => p.BoulderId).ToList();
        var zone = await PersonDay.ZoneOfAsync(db, session.UserId);
        var before = await GymDayRules.OwnBestAsync(db, session.UserId, ids, day, zone, CancellationToken.None);
        var logged = new List<Guid>();
        foreach (var section in picks)
        {
            if (!await GymClimberAccess.OpenForBoulderAsync(db, section.First().BoulderId, session.UserId, SectionAccess.TakePart))
            {
                throw new InvalidOperationException(GymClimberAccess.NotNow);
            }

            // Not counted twice: a send or flash of that day stands, and a try adds nothing to any log of it.
            foreach (var pick in section.Where(p => !before.TryGetValue(p.BoulderId, out var had)
                || (had == AttemptType.Attempt && p.Type != AttemptType.Attempt)))
            {
                AddPastAttempt(db, session, section.Key, pick);
                logged.Add(section.Key);
            }

            await db.SaveChangesAsync();
        }

        return logged;
    }

    private static void AddPastAttempt(BlocwerkDbContext db, ClimbingSession session, Guid sectionId, PastSessionBoulder pick)
    {
        var attempt = new Attempt
        {
            BoulderId = pick.BoulderId, UserId = session.UserId, Type = pick.Type, Timestamp = session.StartedAt, TimeIsWallClock = false,
            ActivityId = session.Activity!.Id,
        };

        // As for a climb by grade placed in a session: its activity reaches back to it.
        if (session.Activity.StartedAt > attempt.Timestamp)
        {
            session.Activity.StartedAt = attempt.Timestamp;
        }

        db.Attempts.Add(attempt);
        db.ActivityLog.Add(AttemptActivityEntries.For(attempt, sectionId));
    }
}
