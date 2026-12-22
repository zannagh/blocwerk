// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Public;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// Whose name a kiosk tablet with nobody picked may show. The tablet hangs in public, so a member is named on it only
/// once they consented to the kiosk (<see cref="WallMember.KioskConsentedAt"/>); everyone else reads as
/// <see cref="PlaceholderName"/>, with no avatar and no id. Setters stay named on the entries that are about setting
/// (<see cref="KeepsName"/>), as the wall's boulder list names them. Erased and system authors stay Ghost. The page reads
/// (<see cref="CommentService"/>, <see cref="ActivityLogService"/>) and the live feed (<c>AuthorVisibility</c>) apply this
/// one rule. A kiosk acting as a member sees what that member sees.
/// </summary>
public static class KioskBylines
{
    /// <summary>The byline of a member who has not consented to the kiosk.</summary>
    public const string PlaceholderName = "A member";

    /// <summary>True for the setter entries whose author the tablet names whatever their consent.</summary>
    public static bool KeepsName(ActivityType type) => type is ActivityType.BoulderCreated or ActivityType.BoulderRevised;

    /// <summary>
    /// The members of <paramref name="wallId"/> who consented to the kiosk, and so whom this session may name. None for
    /// a visitor from a visitor link: the consent was given for the tablet in the gym, not for a remote guest, so a
    /// visitor reads every byline the tablet would mask, and only the setters of setting entries stay named.
    /// </summary>
    public static async Task<HashSet<Guid>> ConsentedAsync(BlocwerkDbContext db, Guid wallId, IKioskContext? kiosk)
    {
        if (KioskViewing.IsVisitor(kiosk))
        {
            return [];
        }

        var ids = await db.WallMembers.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.WallId == wallId && m.KioskConsentedAt != null)
            .Select(m => m.UserId)
            .ToListAsync();
        return ids.ToHashSet();
    }

    /// <summary>
    /// True for a kiosk tablet bound to a wall with nobody picked, or a visitor from a visitor link: the viewers these
    /// bylines are for (a visitor with no consented names at all, see <see cref="ConsentedAsync"/>).
    /// </summary>
    public static async Task<bool> IsRestingKioskAsync(ICurrentUserService users, IKioskContext? kiosk)
    {
        if (KioskViewing.ViewableWallId(kiosk) is null)
        {
            return false;
        }

        return await UserOrNullAsync(users) is null;
    }

    /// <summary>The session's user, or null for a visitor and on a tablet nobody has picked.</summary>
    /// <param name="users">The session.</param>
    public static async Task<User?> UserOrNullAsync(ICurrentUserService users)
    {
        try
        {
            return await users.GetCurrentUserAsync();
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// The author as the tablet may show them: <paramref name="user"/> itself when <paramref name="named"/>, or Ghost
    /// anyway, otherwise a placeholder user that carries no id, no avatar and no personal data.
    /// </summary>
    public static User Mask(User user, bool named)
    {
        if (named || user.IsDeleted || GhostUser.Is(user.Id))
        {
            return user;
        }

        return new User { Id = Guid.Empty, Identifier = string.Empty, DisplayName = PlaceholderName };
    }
}
