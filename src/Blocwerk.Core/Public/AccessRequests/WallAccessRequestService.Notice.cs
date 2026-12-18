// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Public.AccessRequests;

/// <content>The notice to the wall's admins.</content>
public sealed partial class WallAccessRequestService
{
    // One push per wall an hour: the request claims the slot in one statement (nobody else was notified within the hour), and
    // only then does the push go, through the existing notice path. It says how many wait, and neither a name nor a text.
    private async Task NotifyAdminsAsync(BlocwerkDbContext db, WallAccessRequest request, string wallName, DateTimeOffset now, CancellationToken ct)
    {
        if (push is null)
        {
            return;
        }

        try
        {
            var since = now - AccessRequestRules.PushInterval;
            var claimed = await db.WallAccessRequests
                .Where(r => r.Id == request.Id
                            && !db.WallAccessRequests.Any(o => o.WallId == request.WallId && o.AdminsNotifiedAt > since))
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.AdminsNotifiedAt, now), ct) > 0;
            if (!claimed)
            {
                return;
            }

            var waiting = await db.WallAccessRequests.CountAsync(r => r.WallId == request.WallId && r.Status == AccessRequestStatus.Pending, ct);
            var admins = await PushNotificationService.WallAdminIdsAsync(db, request.WallId);
            await push.NotifyAccessRequestedAsync(request.WallId, wallName, waiting, admins);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A notice never undoes or fails the request that caused it.
            logger.LogWarning(ex, "Could not notify the admins of wall {WallId} about a request", request.WallId);
        }
    }
}
