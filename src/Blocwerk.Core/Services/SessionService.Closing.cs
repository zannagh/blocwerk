// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.Sessions;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public partial class SessionService
{
    // Once for the row that changed under us, and once more for good measure.
    private const int CloseAttempts = 3;

    public async Task<ClimbingSession?> FinishSessionAsync(Guid sessionId, Guid? gymId = null)
    {
        using var op = BlocwerkMetrics.TimeOperation("Session.Finish");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            return await RetryOnConcurrentCloseAsync(user.Id, async db =>
            {
                var session = await db.ClimbingSessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == user.Id && s.GymId == gymId);
                if (session is { EndedAt: null })
                {
                    await SessionClosing.CloseAsync(db, session, _clock.GetUtcNow(), _side?.Side);
                    await db.SaveChangesAsync();
                    _logger.LogInformation("Session {SessionId} finished by {UserId}", session.Id, user.Id);
                }

                if (session is not null)
                {
                    await SessionDetails.PlaceAsync(db, session);
                    await SessionDetails.FillAsync(db, session, _clock.GetUtcNow());
                }

                return session;
            });
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    private async Task CloseOpenSessionsAsync(BlocwerkDbContext db, Guid userId)
    {
        var open = await db.ClimbingSessions
            .Where(s => s.UserId == userId && s.EndedAt == null)
            .OrderBy(s => s.StartedAt)
            .ToListAsync();

        foreach (var session in open)
        {
            await SessionClosing.CloseAsync(db, session, _clock.GetUtcNow(), _side?.Side);
        }
    }

    // EndedAt is a concurrency token: when two requests close one session at once, one save wins whole (with its
    // activity) and the other saves nothing, reads again and finds the session closed.
    private async Task<T> RetryOnConcurrentCloseAsync<T>(Guid userId, Func<BlocwerkDbContext, Task<T>> close)
    {
        for (var attempt = 1; ; attempt++)
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = userId;
            try
            {
                return await close(db);
            }
            catch (DbUpdateConcurrencyException) when (attempt < CloseAttempts)
            {
                _logger.LogInformation("A session of {UserId} was closed concurrently; reading it again", userId);
            }
        }
    }
}
