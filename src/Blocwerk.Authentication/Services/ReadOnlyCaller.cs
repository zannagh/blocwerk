// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Core.Data;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Authentication.Services;

/// <summary>
/// Whose account a signed-in principal is, read only: the same order as <c>CurrentUserService</c> resolves it (the
/// <c>uid</c> claim, then the provider identity, then the full identifier), but it never signs anybody out, creates an
/// account, back-fills an identity or syncs a role. For code that only needs to know who is asking, such as a rate
/// limit. It does not say the account may still sign in (erased, suspended): whether it may act is the session's own
/// decision, and a caller of this checks liveness where it matters.
/// </summary>
public static class ReadOnlyCaller
{
    /// <summary>The id of the account <paramref name="principal"/> names, or null when it names none.</summary>
    /// <param name="principal">The request's principal.</param>
    /// <param name="db">A context to read with; nothing is saved on it.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The user id, or null.</returns>
    public static async Task<Guid?> UserIdAsync(ClaimsPrincipal principal, BlocwerkDbContext db, CancellationToken ct)
    {
        if (principal.Identity is not ClaimsIdentity { IsAuthenticated: true } identity)
        {
            return null;
        }

        if (ClaimedUserId(principal) is { } claimed)
        {
            return claimed;
        }

        var (provider, subject) = (identity.GetProvider(), identity.ToUserId());
        if (!string.IsNullOrEmpty(provider) && !string.IsNullOrEmpty(subject)
            && await LegacyIdentityResolver.FindByProviderIdentityAsync(db, provider, subject) is { } owner)
        {
            return owner.Id;
        }

        var identifier = identity.ToUserIdentifier();
        return identifier.Length == 0
            ? null
            : await db.Users.AsNoTracking().Where(u => u.Identifier == identifier).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(ct);
    }

    /// <summary>The user id a principal carries as its <c>uid</c> claim, which needs no lookup; null when it carries none.</summary>
    /// <param name="principal">The request's principal.</param>
    /// <returns>The claimed id, or null.</returns>
    public static Guid? ClaimedUserId(ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirst("uid")?.Value, out var id) ? id : null;

    /// <summary>A stable name for the principal's identity, to remember its lookup under; empty when it has none.</summary>
    /// <param name="principal">The request's principal.</param>
    /// <returns>The provider, subject and name joined.</returns>
    public static string IdentityKey(ClaimsPrincipal principal) =>
        principal.Identity is ClaimsIdentity identity ? $"{identity.GetProvider()}|{identity.ToUserId()}|{identity.ToUserName()}" : string.Empty;
}
