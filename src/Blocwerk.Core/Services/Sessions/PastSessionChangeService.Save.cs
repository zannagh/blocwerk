// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services.Sessions;

/// <content>
/// Saving a change in its transaction: the session, its entry, its climbs by grade and ticks on a wall first, then the ticks
/// of a gym a section at a time, as adding a past session does: a context writes in one open section only.
/// </content>
public sealed partial class PastSessionChangeService
{
    private static async Task SaveAsync(BlocwerkDbContext db, Guid userId, List<ClimbMove> moves, CancellationToken ct)
    {
        var inSections = moves.Where(m => m.Climb.Attempt?.Boulder.Wall.Kind == WallKind.Section).ToList();
        RefuseClosed(inSections);
        foreach (var move in moves.Except(inSections))
        {
            move.Climb.MoveTo(move.At);
        }

        await db.SaveChangesAsync(ct);
        foreach (var section in inSections.GroupBy(m => m.Climb.Attempt!.Boulder.WallId))
        {
            // A gym the climber may not climb in now: the transaction is rolled back, nothing is written.
            if (!await GymClimberAccess.OpenAsync(db, section.Key, userId, SectionAccess.TakePart, ct))
            {
                throw new InvalidOperationException(GymClimberAccess.NotNow);
            }

            foreach (var move in section)
            {
                move.Climb.MoveTo(move.At);
            }

            await db.SaveChangesAsync(ct);
        }
    }

    // Before anything is saved: a tick in a section closed since refuses the change, and says which section.
    private static void RefuseClosed(List<ClimbMove> inSections)
    {
        if (inSections.Select(m => m.Climb.Attempt!.Boulder.Wall).FirstOrDefault(w => !w.IsActive) is { } closed)
        {
            throw new PastSessionSectionClosedException(closed.Name);
        }
    }
}
