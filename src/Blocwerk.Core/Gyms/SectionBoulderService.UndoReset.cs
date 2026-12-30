// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms.Plan;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <summary>Undoing a reset that was a mistake.</summary>
public sealed partial class SectionBoulderService
{
    /// <summary>For how many days after it a reset can be undone. Later the wall was really set anew.</summary>
    public const int UndoResetDays = 7;

    /// <summary>The answer when nothing of the reset is in the archive any more, or it was too long ago.</summary>
    public const string NoResetMessage = "This reset can't be undone any more. Reload the page.";

    /// <inheritdoc />
    public async Task<SectionBringBack> UndoResetAsync(Guid sectionId, DateTimeOffset at, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync(ct);
        await using var held = db;
        TermsGuard.EnsureAccepted(user, kiosk);
        if (!await GymClimberAccess.OpenAsync(db, sectionId, user.Id, SectionAccess.Manage, ct))
        {
            throw new UnauthorizedAccessException(NotAllowed);
        }

        var section = await db.Walls.AsNoTracking().Where(w => w.Id == sectionId).Select(w => new { w.GymId, w.Name, w.IsActive }).SingleAsync(ct);
        var gymId = section.GymId!.Value;
        if (!section.IsActive || !(await ResetTimesAsync(db, gymId, ct)).Contains(at))
        {
            throw new UserFacingException(NoResetMessage);
        }

        var result = await BringBackTogetherAsync(
            db,
            sectionId,
            await GoneWithAsync(db, sectionId, at, ct),
            () => GoneWithAsync(db, sectionId, at, ct),
            count => new GymLogEntry { GymId = gymId, ActorId = user.Id, Type = GymLogType.SectionResetUndone, Details = $"{count} boulders in {section.Name}" },
            ct,
            also: () => SectionArchiving.DropDateAsync(db, sectionId, ct));
        if (result is { BroughtBack: 0, Left: 0 })
        {
            throw new UserFacingException(NoResetMessage);
        }

        logger.LogInformation("Reset of section {SectionId} undone by {UserId}: {Count} boulders back", sectionId, user.Id, result.BroughtBack);
        return result;
    }

    private static async Task<SectionLastReset?> LastResetAsync(BlocwerkDbContext db, Guid gymId, Guid sectionId, CancellationToken ct)
    {
        var resets = await ResetTimesAsync(db, gymId, ct);
        if (resets.Count == 0)
        {
            return null;
        }

        var earliest = resets.Min();
        var gone = await db.Boulders.AsNoTracking()
            .Where(b => b.WallId == sectionId && b.IsArchived && b.TakenDown == null && b.ArchivedAt >= earliest)
            .Select(b => b.ArchivedAt!.Value).ToListAsync(ct);
        return gone.Where(resets.Contains).GroupBy(at => at).OrderByDescending(g => g.Key)
            .Select(g => new SectionLastReset(g.Key, g.Count())).FirstOrDefault();
    }

    // Of all the gym's sections: an entry names its section, which can be renamed. The time ties it to the boulders.
    private static async Task<HashSet<DateTimeOffset>> ResetTimesAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct)
    {
        var since = DateTimeOffset.UtcNow.AddDays(-UndoResetDays);
        return [.. await db.GymLog.AsNoTracking()
            .Where(e => e.GymId == gymId && e.Type == GymLogType.SectionReset && e.Timestamp >= since)
            .Select(e => e.Timestamp).ToListAsync(ct)];
    }

    // The newest set first: those come back where not all fit.
    private static async Task<IReadOnlyList<Guid>> GoneWithAsync(BlocwerkDbContext db, Guid sectionId, DateTimeOffset at, CancellationToken ct) =>
        (await db.Boulders.AsNoTracking()
            .Where(b => b.WallId == sectionId && b.IsArchived && b.TakenDown == null && b.ArchivedAt == at)
            .Select(b => new { b.Id, b.SetOn, b.CreatedAt }).ToListAsync(ct))
        .OrderByDescending(b => b.SetOn).ThenByDescending(b => b.CreatedAt).Select(b => b.Id).ToList();
}
