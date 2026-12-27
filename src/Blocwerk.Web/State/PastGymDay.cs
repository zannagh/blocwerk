// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.State;

/// <summary>
/// Per-circuit cache of what hung in the gym of the past session open for logging, on its day: the gym page, the map, a
/// section and a boulder's buttons show the gym as it was then and send a tick into the session only for what hung.
/// </summary>
public sealed class PastGymDay
{
    private readonly ISectionBoulderService boulders;
    private readonly ILogger<PastGymDay> log;
    private (Guid Session, DateTimeOffset Start)? key;
    private GymDay? day;
    private HashSet<Guid> hung = [];

    public PastGymDay(ISectionBoulderService boulders, ILogger<PastGymDay> log)
    {
        this.boulders = boulders;
        this.log = log;
    }

    /// <summary>What hung in the session's gym on its day; null for a session in no gym, or when it could not be read.</summary>
    /// <param name="past">The past session open for logging.</param>
    /// <returns>The day, read once per session and start.</returns>
    public async Task<GymDay?> ReadAsync(ClimbingSession past)
    {
        if (past.GymId is null)
        {
            return null;
        }

        if (key == (past.Id, past.StartedAt))
        {
            return day;
        }

        try
        {
            day = await boulders.OnSessionDayAsync(past.Id);
        }
        catch (Exception ex)
        {
            // Without the day the pages show the gym as it is now; a tick the server refuses says why.
            log.LogWarning(ex, "Could not read the day of past session {SessionId}", past.Id);
            day = null;
        }

        hung = day is null ? [] : [.. day.Sections.SelectMany(s => s.Boulders).Select(b => b.Id)];
        key = (past.Id, past.StartedAt);
        return day;
    }

    /// <summary>Whether a boulder hung on the day last read; true when that day is not known, so nothing is held back.</summary>
    /// <param name="boulderId">The boulder.</param>
    /// <returns>Whether a tick on it may go into the session.</returns>
    public bool Hung(Guid boulderId) => day is null || hung.Contains(boulderId);
}
