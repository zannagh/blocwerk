// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Blocwerk.Core.Access;

/// <summary>
/// The rows that are not a guest changing a wall: the app's own bookkeeping, the person's own account and training, and
/// the few things a read-only member must still be able to do (leave, withdraw kiosk consent, end an open session, open
/// the 3D view).
/// </summary>
internal static class GuestWriteExemptions
{
    // Written beside another change (feed, journal), or the person's own: their account and their training history,
    // whose grouping row names the wall they climbed on without being part of it.
    private static readonly HashSet<Type> NotWallData =
    [
        typeof(WallChange), typeof(ChangeJournalBatch), typeof(ChangeJournalEntry), typeof(JournalBlob),
        typeof(User), typeof(Activity), typeof(HangboardSession), typeof(PullupSession),
    ];

    public static bool Allows(EntityEntry entry, Guid actor) =>
        NotWallData.Contains(entry.Metadata.ClrType) || entry.Entity switch
        {
            WallMember own => own.UserId == actor && IsLeavingOrRevoking(entry, own),
            ClimbingSession own => own.UserId == actor && entry.State == EntityState.Modified
                                   && OnlyChanges(entry, nameof(ClimbingSession.EndedAt)),
            ActivityLogEntry log => entry.State == EntityState.Added && log.Type == ActivityType.MemberLeft && log.UserId == actor,
            WallVisitLink link => link.Scope == WallVisitScope.View3D,
            _ => false,
        };

    private static bool IsLeavingOrRevoking(EntityEntry entry, WallMember member) =>
        entry.State == EntityState.Deleted
        || (entry.State == EntityState.Modified
            && !entry.Property(nameof(WallMember.Role)).IsModified
            && member.KioskConsentedAt is null);

    private static bool OnlyChanges(EntityEntry entry, string property) =>
        entry.Properties.Where(p => p.IsModified).All(p => p.Metadata.Name == property);
}
