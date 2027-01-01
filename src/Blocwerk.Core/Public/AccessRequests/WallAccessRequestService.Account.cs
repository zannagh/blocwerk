// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public.AccessRequests;

/// <content>What the admins are shown of an account, and what an app that does not say so must send instead.</content>
public sealed partial class WallAccessRequestService
{
    /// <summary>The refusal for an app that does not tell the person, from an account that shares nothing, with no name typed.</summary>
    public const string NameNeeded = "Please add your name, so that the wall's admins know who asks. Or ask on the website.";

    private static async Task<AccessRequestAccount> AccountAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new { u.DisplayName, u.CustomDisplayName, u.Email, u.EmailVerified })
            .FirstAsync(ct);
        var email = string.IsNullOrWhiteSpace(user.Email) ? null : user.Email;
        return new AccessRequestAccount(Named(user.CustomDisplayName, user.DisplayName), email) { EmailConfirmed = email is not null && user.EmailVerified };
    }

    // Nobody comes in without a name: an app that does not show the account needs a typed one, or an account that shares its own.
    private static async Task EnsureNamedAsync(BlocwerkDbContext db, Guid userId, string? typed, CancellationToken ct)
    {
        if (typed is null && !(await PublicSharingConsent.SharingAsync(db, [userId], ct)).Contains(userId))
        {
            throw new UserFacingException(NameNeeded);
        }
    }
}
