// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Access;

/// <summary>
/// The section a boulder stands in, for the services that know only the boulder. All of them leave a wall's boulder to the
/// wall filter and the membership checks.
/// </summary>
public static partial class GymClimberAccess
{
    /// <summary>
    /// Opens the section <paramref name="boulderId"/> stands in when the person may have <paramref name="access"/> there.
    /// Without it, or for a wall's boulder, the context stays as it was and the wall filter answers as always. A draft is
    /// for whoever added it and the people who run the gym: climbers are no members who share drafts. So is one that was taken
    /// down, and nobody takes part there: the gym's people change it or bring it back (<see cref="OpenToChangeAsync"/>).
    /// </summary>
    /// <param name="db">The caller's context.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="userId">The person.</param>
    /// <param name="access">What they want to do.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>Whether a section was opened.</returns>
    /// <exception cref="TermsNotAcceptedException">Only the accepted rules are missing to take part.</exception>
    public static Task<bool> OpenForBoulderAsync(
        BlocwerkDbContext db, Guid boulderId, Guid userId, SectionAccess access, CancellationToken ct = default) =>
        OpenForAsync(db, boulderId, userId, access, change: false, ct);

    /// <summary>
    /// Opens the section to change the boulder itself: as for taking part there, and for the people who run the gym also one
    /// that was taken down. The caller checks what they may change.
    /// </summary>
    /// <param name="db">The caller's context.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="userId">The person.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>Whether a section was opened.</returns>
    /// <exception cref="TermsNotAcceptedException">Only the accepted rules are missing.</exception>
    internal static Task<bool> OpenToChangeAsync(BlocwerkDbContext db, Guid boulderId, Guid userId, CancellationToken ct = default) =>
        OpenForAsync(db, boulderId, userId, SectionAccess.TakePart, change: true, ct);

    private static async Task<bool> OpenForAsync(
        BlocwerkDbContext db, Guid boulderId, Guid userId, SectionAccess access, bool change, CancellationToken ct)
    {
        var boulder = await db.Boulders.IgnoreQueryFilters().AsNoTracking()
            .Where(b => b.Id == boulderId && b.Wall.Kind == WallKind.Section)
            .Select(b => new { b.WallId, b.Wall.GymId, b.IsDraft, b.TakenDown, b.CreatedByUserId })
            .FirstOrDefaultAsync(ct);
        if (boulder?.GymId is not { } gymId
            || (boulder.TakenDown is not null && access == SectionAccess.TakePart && !change)
            || ((boulder.IsDraft || boulder.TakenDown is not null)
                && (boulder.CreatedByUserId != userId || (boulder.TakenDown is not null && access >= SectionAccess.TakePart))
                && !await RunsGymAsync(db, gymId, userId, ct)))
        {
            return false;
        }

        if (await OpenAsync(db, boulder.WallId, userId, access, ct))
        {
            return true;
        }

        return access == SectionAccess.TakePart && await LacksOnlyTheRulesAsync(db, boulder.WallId, userId, ct)
            ? throw new TermsNotAcceptedException()
            : false;
    }

    /// <summary>
    /// Whether the boulder stands in a section, so that its author may take back what they wrote there: in a hidden gym, in
    /// an archived section and while barred too. The caller checks that it is theirs. Never on a kiosk tablet.
    /// </summary>
    /// <param name="db">Any context.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>Whether own content there may go.</returns>
    public static async Task<bool> MayTakeBackAsync(BlocwerkDbContext db, Guid boulderId, CancellationToken ct = default) =>
        db.KioskWallId is null && !db.PublicOnly && await SectionOfAsync(db, boulderId, ct) is not null;

    // Somebody barred, or in front of a closed section, is refused as such and not asked for the rules first.
    private static async Task<bool> LacksOnlyTheRulesAsync(BlocwerkDbContext db, Guid sectionId, Guid userId, CancellationToken ct) =>
        db.KioskWallId is null && !db.PublicOnly
        && await db.Walls.IgnoreQueryFilters().AnyAsync(
            w => w.Id == sectionId && w.IsActive && !w.Gym!.IsHidden
                && !db.GymBars.Any(b => b.GymId == w.GymId && b.UserId == userId)
                && db.Users.Any(u => u.Id == userId && u.DeletedAt == null && u.SuspendedAt == null && u.TermsAcceptedAt == null),
            ct);

    private static Task<Guid?> SectionOfAsync(BlocwerkDbContext db, Guid boulderId, CancellationToken ct) =>
        db.Walls.IgnoreQueryFilters()
            .Where(w => w.Kind == WallKind.Section && db.Boulders.Any(b => b.Id == boulderId && b.WallId == w.Id))
            .Select(w => (Guid?)w.Id)
            .FirstOrDefaultAsync(ct);
}
