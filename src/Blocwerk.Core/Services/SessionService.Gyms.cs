// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services.Sessions;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public partial class SessionService
{
    public async Task<ClimbingSession> StartGymSessionAsync(Guid gymId, Guid? clientRequestId = null)
    {
        ClientRequestIds.EnsureValid(clientRequestId);
        using var op = BlocwerkMetrics.TimeOperation("Session.StartInGym");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // First, so a retried start answers its session also once the gym was hidden.
            if (await ReplayedStartAsync(db, user.Id, clientRequestId, _clock.GetUtcNow()) is { } replayed)
            {
                return replayed.GymId == gymId
                    ? replayed
                    : throw new ArgumentOutOfRangeException(nameof(clientRequestId), ReusedRequestIdMessage);
            }

            // Nobody starts in a hidden gym, its maintainers included: it takes no climbs either.
            if (!await db.Gyms.AnyAsync(g => g.Id == gymId && !g.IsHidden))
            {
                throw new InvalidOperationException(GymService.NotFoundMessage);
            }

            var session = await RetryOnConcurrentCloseAsync(user.Id, closing => ReplaceOpenSessionAsync(closing, user.Id, null, gymId, clientRequestId));
            _logger.LogInformation("Session {SessionId} started in gym {GymId} by {UserId}", session.Id, gymId, user.Id);
            await SessionDetails.PlaceAsync(db, session);
            await SessionDetails.FillAsync(db, session, _clock.GetUtcNow());
            return session;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }
}
