// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.Apns;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// The APNs half of the fan-out: the same recipients and opt-outs as Web Push, expanded to the companion app's device
/// tokens whose device key is still valid (not revoked, not expired), and one queued send per device.
/// </summary>
public sealed partial class PushNotificationService
{
    private async Task EnqueueApnsAsync(BlocwerkDbContext db, IEnumerable<Guid> userIds, PushPayload payload, NotificationType? type)
    {
        var targets = await ResolveApnsTargetsAsync(db, userIds, type, DateTimeOffset.UtcNow);
        var collapseId = ApnsPayload.CollapseId(payload.Tag);
        foreach (var target in targets)
        {
            var json = ApnsPayload.Build(payload, target.InstanceUrl);
            apnsQueue.TryEnqueue(new ApnsSendJob(target.DeviceId, target.Token, target.Environment, json, collapseId));
        }
    }

    /// <summary>
    /// The devices to push to: the enabled recipients' tokens, skipping a token whose device key was revoked or has
    /// expired. Pure over <paramref name="db"/>, so it is unit-testable.
    /// </summary>
    internal static async Task<List<ApnsSendTarget>> ResolveApnsTargetsAsync(
        BlocwerkDbContext db, IEnumerable<Guid> userIds, NotificationType? type, DateTimeOffset now)
    {
        var enabled = await EnabledUserIdsAsync(db, userIds, type);
        if (enabled.Count == 0)
        {
            return [];
        }

        var rows = await db.ApnsDevices
            .Where(d => enabled.Contains(d.UserId) && d.ApiKey.RevokedAt == null)
            .Select(d => new { d.Id, d.Token, d.Environment, d.InstanceUrl, d.ApiKey.ExpiresAt })
            .ToListAsync();

        // Expiry is compared here, not in SQL: the key's expiry is a DateTimeOffset, which not every provider compares.
        return rows
            .Where(r => r.ExpiresAt is not { } expires || expires > now)
            .Select(r => new ApnsSendTarget(r.Id, r.Token, r.Environment, r.InstanceUrl))
            .ToList();
    }
}
