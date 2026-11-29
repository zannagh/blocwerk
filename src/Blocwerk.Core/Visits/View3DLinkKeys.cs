// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Linq.Expressions;
using Blocwerk.Core.Data;
using Blocwerk.Core.DeviceLinks;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Visits;

/// <summary>
/// The device key a 3D view link was made with must still work: the member's own device key, not revoked, not expired,
/// not idle past <see cref="DeviceLinkPolicy.DeviceKeyIdleLifetime"/>. Links without a key (visitor links) pass.
/// </summary>
internal static class View3DLinkKeys
{
    public static Expression<Func<WallVisitLink, bool>> StillLive(BlocwerkDbContext db, DateTimeOffset now)
    {
        var idleSince = now - DeviceLinkPolicy.DeviceKeyIdleLifetime;
        return l => l.ApiKeyId == null
                    || db.ApiKeys.IgnoreQueryFilters().Any(k => k.Id == l.ApiKeyId
                                                                && k.UserId == l.CreatedByUserId
                                                                && k.IsDevice
                                                                && k.RevokedAt == null
                                                                && (k.ExpiresAt == null || k.ExpiresAt > now)
                                                                && (k.LastUsedAt ?? k.CreatedAt) > idleSince);
    }
}
