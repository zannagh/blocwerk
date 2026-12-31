// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Access;

/// <summary>
/// The one answer to "what may this person do in this gym section", and the only place that opens one on a context
/// (<see cref="BlocwerkDbContext.OpenSectionId"/>). The gym's admins and moderators do everything there. Anybody else signed
/// in reads the open sections of a gym that is not hidden, and takes part unless the gym barred them; a closed section is
/// for the gym's own people. An app administrator may open a closed one too, to look only, because they judge reports of
/// what is in it: by its link, it stands in no list and on no map for them. Never from a kiosk tablet or a visit, and
/// never a suspended account.
/// </summary>
public static partial class GymClimberAccess
{
    /// <summary>
    /// The refusal to somebody who may read a section's boulder but not take part there: barred from the gym, or the section
    /// is closed. A section has no members to speak of. The endpoints know it by this text and answer 403.
    /// </summary>
    public const string NotNow = "You can't add anything here right now.";

    /// <summary>
    /// Opens <paramref name="sectionId"/> on <paramref name="db"/> when the person may have <paramref name="access"/>
    /// there. In an archived section nobody takes part, and only the gym's own people still manage it; they and app
    /// administrators read it.
    /// </summary>
    /// <param name="db">The caller's context; it sees this one section from now on.</param>
    /// <param name="sectionId">The section.</param>
    /// <param name="userId">The person.</param>
    /// <param name="access">What they want to do.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>False when it is no section or they may not; the context is left as it was.</returns>
    public static async Task<bool> OpenAsync(
        BlocwerkDbContext db, Guid sectionId, Guid userId, SectionAccess access, CancellationToken ct = default)
    {
        var section = await db.Walls.IgnoreQueryFilters().AsNoTracking()
            .Where(w => w.Id == sectionId && w.Kind == WallKind.Section)
            .Select(w => new { w.GymId, w.IsActive })
            .FirstOrDefaultAsync(ct);
        if (section?.GymId is not { } gymId
            || !await db.Gyms.AnyAsync(g => g.Id == gymId, ct)
            || (access == SectionAccess.TakePart && !section.IsActive)
            || !(await RunsGymAsync(db, gymId, userId, ct)
                || (section.IsActive
                    ? await IsOpenToClimberAsync(db, gymId, userId, access, ct)
                    : access == SectionAccess.Read && await MayLookAsync(db, userId, ct))))
        {
            return false;
        }

        db.OpenSection(sectionId, access);
        return true;
    }

    /// <summary>Whether the person may read the gym's sections, without opening one.</summary>
    /// <param name="db">Any context; a kiosk's or a visitor's is refused.</param>
    /// <param name="gymId">The gym.</param>
    /// <param name="userId">The person.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>Whether they may.</returns>
    public static async Task<bool> MayReadAsync(BlocwerkDbContext db, Guid gymId, Guid userId, CancellationToken ct = default) =>
        await RunsGymAsync(db, gymId, userId, ct) || await IsOpenToClimberAsync(db, gymId, userId, SectionAccess.Read, ct);

    /// <summary>Whether the person may add boulders to the gym's sections and mark any there as gone: its own people, and every climber who may take part where the gym allows it.</summary>
    /// <param name="db">Any context; a kiosk's or a visitor's is refused.</param>
    /// <param name="gymId">The gym.</param>
    /// <param name="userId">The person.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>Whether they may.</returns>
    public static async Task<bool> MayAddBouldersAsync(BlocwerkDbContext db, Guid gymId, Guid userId, CancellationToken ct = default) =>
        await RunsGymAsync(db, gymId, userId, ct)
        || (await db.Gyms.AnyAsync(g => g.Id == gymId && g.ClimbersAddBoulders, ct)
            && await IsOpenToClimberAsync(db, gymId, userId, SectionAccess.TakePart, ct));

    /// <summary>Opens a section that is being added, so it can be saved, when the person helps run its gym.</summary>
    /// <param name="db">The caller's context.</param>
    /// <param name="section">The new section, not saved yet.</param>
    /// <param name="userId">The person.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>False when they may not.</returns>
    internal static async Task<bool> OpenNewAsync(BlocwerkDbContext db, Wall section, Guid userId, CancellationToken ct)
    {
        if (section is not { Kind: WallKind.Section, GymId: { } gymId } || !await RunsGymAsync(db, gymId, userId, ct))
        {
            return false;
        }

        db.OpenSection(section.Id, SectionAccess.Manage);
        return true;
    }

    /// <summary>Whether the person is an admin or a moderator of the gym and can act now. Asks the database, for pages opened before a suspension.</summary>
    /// <param name="db">Any context; a kiosk's or a visitor's is refused.</param>
    /// <param name="gymId">The gym.</param>
    /// <param name="userId">The person.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>Whether they run it.</returns>
    internal static async Task<bool> RunsGymAsync(BlocwerkDbContext db, Guid gymId, Guid userId, CancellationToken ct) =>
        db.KioskWallId is null && !db.PublicOnly && userId != Guid.Empty
        && await db.GymMembers.IgnoreQueryFilters().AnyAsync(
            m => m.GymId == gymId && m.UserId == userId && m.User.DeletedAt == null && m.User.SuspendedAt == null, ct);

    // Into a closed section, of whatever gym: an app administrator, who can act now.
    private static async Task<bool> MayLookAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct) =>
        db.KioskWallId is null && !db.PublicOnly && await AppAdminGuard.IsAppAdminAsync(db, userId, ct);

    // Somebody with no role in the gym. Taking part also needs the rules accepted and no bar.
    private static async Task<bool> IsOpenToClimberAsync(BlocwerkDbContext db, Guid gymId, Guid userId, SectionAccess access, CancellationToken ct) =>
        access != SectionAccess.Manage && db.KioskWallId is null && !db.PublicOnly
        && await db.Gyms.AnyAsync(g => g.Id == gymId && !g.IsHidden, ct)
        && await db.Users.IgnoreQueryFilters().AnyAsync(
            u => u.Id == userId && u.DeletedAt == null && u.SuspendedAt == null
                && (access == SectionAccess.Read
                    || (u.TermsAcceptedAt != null && !db.GymBars.Any(b => b.GymId == gymId && b.UserId == u.Id))), ct);
}
