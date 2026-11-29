// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Contracts.Feed.Payloads;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Blocwerk.Core.Feed.Structure;

/// <summary>
/// <see cref="WallMember"/>: <c>member.changed</c> for the wall's members (the member's user id and role, nothing else: the
/// kiosk consent and PIN columns never leave the row, and a change to them alone writes nothing). A subscription's audiences are fixed when it starts, so a member
/// who loses some of them also gets <c>access.revoked</c>, addressed to that user alone: removed (payload null, their views
/// leave the wall) or demoted (payload <c>{ role }</c>, the new role, so their views subscribe again with the audiences
/// that role still has and stop receiving, say, a setter's draft rows). An added member (a join, or the owner of a wall
/// just created) gets <c>walls.changed</c>, addressed to them alone: they had no subscription that could reach them. A
/// removed member (removed by an admin, or left) gets <c>walls.changed</c> too, so their wall lists drop the wall.
/// </summary>
internal sealed class WallMemberFeedMapper : IFeedMapper
{
    // The kiosk picker's consent and PIN: no member's view shows them, so a change to them alone writes nothing.
    private static readonly IReadOnlySet<string> Unseen = new HashSet<string>(StringComparer.Ordinal)
    {
        nameof(WallMember.KioskConsentedAt), nameof(WallMember.KioskPinHash), nameof(WallMember.KioskPinLength),
    };

    public IReadOnlyCollection<Type> EntityTypes { get; } = [typeof(WallMember)];

    public void Map(EntityEntry entry, FeedMapContext context)
    {
        if (FeedEntryValues.OnlyModified(entry, Unseen))
        {
            return;
        }

        var member = (WallMember)entry.Entity;
        var role = FeedEntryValues.Value<WallRole>(entry, nameof(WallMember.Role));
        context.Add(StructureRows.Row(FeedKinds.MemberChanged, member.WallId, member.UserId, FeedAudience.Members, new MemberPayload(role.ToString())));

        if (entry.State == EntityState.Added)
        {
            context.Add(AddressedTo(FeedKinds.WallsChanged, member, null));
            return;
        }

        var removed = entry.State == EntityState.Deleted;
        var demoted = entry.State == EntityState.Modified && Rank(role) < Rank(FeedEntryValues.Original<WallRole>(entry, nameof(WallMember.Role)));
        if (!removed && !demoted)
        {
            return;
        }

        context.Add(AddressedTo(FeedKinds.AccessRevoked, member, removed ? null : new MemberPayload(role.ToString())));
        if (removed)
        {
            // Removed or left: the person's wall lists (every device, through /api/me/changes) drop the wall.
            context.Add(AddressedTo(FeedKinds.WallsChanged, member, null));
        }
    }

    private static WallChange AddressedTo(string kind, WallMember member, FeedPayload? payload)
    {
        var row = StructureRows.Row(kind, member.WallId, member.WallId, FeedAudience.User, payload);
        row.AudienceUserId = member.UserId;
        return row;
    }

    // Capability order (owner ⊇ admin ⊇ moderator ⊇ member, see WallRole): any step down may drop an audience.
    private static int Rank(WallRole role) => role switch
    {
        WallRole.Admin => 3,
        WallRole.Moderator => 2,
        WallRole.Member => 1,
        _ => 0,
    };
}
