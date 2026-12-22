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
    /// Without it, or for a wall's boulder, the context stays as it was and the wall filter answers as always.
    /// </summary>
    /// <param name="db">The caller's context.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="userId">The person.</param>
    /// <param name="access">What they want to do.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>Whether a section was opened.</returns>
    public static async Task<bool> OpenForBoulderAsync(
        BlocwerkDbContext db, Guid boulderId, Guid userId, SectionAccess access, CancellationToken ct = default) =>
        await SectionOfAsync(db, boulderId, ct) is { } sectionId && await OpenAsync(db, sectionId, userId, access, ct);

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

    private static Task<Guid?> SectionOfAsync(BlocwerkDbContext db, Guid boulderId, CancellationToken ct) =>
        db.Walls.IgnoreQueryFilters()
            .Where(w => w.Kind == WallKind.Section && db.Boulders.Any(b => b.Id == boulderId && b.WallId == w.Id))
            .Select(w => (Guid?)w.Id)
            .FirstOrDefaultAsync(ct);
}
