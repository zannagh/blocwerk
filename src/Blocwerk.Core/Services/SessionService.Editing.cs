// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.Sessions;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

public partial class SessionService
{
    /// <summary>The refusal of a change to a session that is no longer live.</summary>
    public const string SessionEndedMessage = "This session has ended.";

    /// <summary>The refusal of a project that is not a boulder of the session's wall the caller can read.</summary>
    public const string ProjectNotOnWallMessage = "This boulder is not on the wall of your session.";

    public Task<SessionEdit> SetProjectAsync(Guid sessionId, Guid? boulderId) =>
        EditLiveAsync("Session.SetProject", sessionId, null, async (db, session) =>
        {
            if (boulderId is { } id && await SessionDetails.ReadableAsync(db, session.WallId, id) is null)
            {
                return ProjectNotOnWallMessage;
            }

            session.ProjectBoulderId = boulderId;
            return null;
        });

    public Task<SessionEdit> KeepSessionAsync(Guid sessionId, Guid? gymId = null) =>
        EditLiveAsync("Session.Keep", sessionId, gymId, (_, session) =>
        {
            session.KeptAt = _clock.GetUtcNow();
            return Task.FromResult<string?>(null);
        });

    // The change answers why it is refused, or null once it is made on the tracked row.
    private async Task<SessionEdit> EditLiveAsync(
        string operation, Guid sessionId, Guid? gymId, Func<BlocwerkDbContext, ClimbingSession, Task<string?>> change)
    {
        using var op = BlocwerkMetrics.TimeOperation(operation);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            return await RetryOnConcurrentCloseAsync(user.Id, async db =>
            {
                var session = await db.ClimbingSessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == user.Id && s.GymId == gymId);
                if (session is null)
                {
                    return SessionEdit.NotFound;
                }

                var now = _clock.GetUtcNow();
                if (session.EndedAt is not null || await SessionClosing.CloseIfExpiredAsync(db, session, now))
                {
                    await db.SaveChangesAsync();
                    return SessionEdit.Refused(SessionEndedMessage);
                }

                if (await change(db, session) is { } refusal)
                {
                    return SessionEdit.Refused(refusal);
                }

                await db.SaveChangesAsync();
                await SessionDetails.PlaceAsync(db, session);
                await SessionDetails.FillAsync(db, session, now);
                return new SessionEdit(session);
            });
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }
}
