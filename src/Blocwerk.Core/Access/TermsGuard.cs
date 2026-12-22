// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Access;

/// <summary>
/// The one check that refuses user-generated content (comments, beta videos) from an account that has not agreed to the
/// community rules. Services call it where they post; reads and admin or content-management writes never do.
/// </summary>
/// <remarks>
/// A kiosk session is exempt: its acting person cannot agree on the tablet (<c>ITermsService.AcceptAsync</c> refuses a
/// kiosk), so refusing them would lock them out for good. Guests and anonymous callers have no write path that reaches
/// here, and keep their own refusals.
/// </remarks>
public static class TermsGuard
{
    /// <summary>Refuses a person who has not agreed to the terms; a kiosk is let through.</summary>
    /// <exception cref="TermsNotAcceptedException"><paramref name="user"/> has not agreed.</exception>
    public static void EnsureAccepted(User user, IKioskContext? kioskContext)
    {
        if (user.TermsAcceptedAt is null && kioskContext is not { IsKiosk: true })
        {
            throw new TermsNotAcceptedException();
        }
    }
}
