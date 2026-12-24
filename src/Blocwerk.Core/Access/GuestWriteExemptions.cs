// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Blocwerk.Core.Access;

/// <summary>
/// The rows that are not a guest changing a wall: the app's own bookkeeping, the person's own account and training, and
/// the few things a read-only member must still be able to do (join again, leave, withdraw kiosk consent, end an open
/// session, open the 3D view for themselves, report content).
/// </summary>
internal static class GuestWriteExemptions
{
    // Written beside another change (feed, journal), or the person's own: their account and their training history,
    // whose grouping row names the wall they climbed on without being part of it. The journal's three are in
    // WallLessEntities too, on purpose: either list alone lets them pass.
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
                                   && OnlyChanges(
                                       entry,
                                       nameof(ClimbingSession.EndedAt),
                                       nameof(ClimbingSession.AutoClosed),
                                       nameof(ClimbingSession.ActivityId)),
            // Their own leaving, and their own joining: a former guest is a guest again by the time it is logged.
            ActivityLogEntry log => entry.State == EntityState.Added
                                    && log.Type is ActivityType.MemberLeft or ActivityType.MemberJoined
                                    && log.UserId == actor && log.BoulderId is null,
            WallVisitLink link => link.Scope == WallVisitScope.View3D && link.CreatedByUserId == actor,
            // A guest may report what they see: a report changes no wall data.
            ContentReport report => entry.State == EntityState.Added && report.ReporterId == actor,
            _ => false,
        };

    private static bool IsLeavingOrRevoking(EntityEntry entry, WallMember member) =>
        entry.State == EntityState.Deleted
        || (entry.State == EntityState.Modified
            && !entry.Property(nameof(WallMember.Role)).IsModified
            && member.KioskConsentedAt is null);

    private static bool OnlyChanges(EntityEntry entry, params string[] properties) =>
        entry.Properties.Where(p => p.IsModified).All(p => properties.Contains(p.Metadata.Name));
}
