// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>
/// The signed-in person's agreement to the community rules (<see cref="Entities.User.TermsAcceptedAt"/>). New accounts
/// agree at sign-up; an older account agrees once, through the notice shown until it has.
/// </summary>
public interface ITermsService
{
    /// <summary>Records that the signed-in person agrees; an account that already agreed keeps its first date.</summary>
    /// <exception cref="UnauthorizedAccessException">Nobody is signed in.</exception>
    /// <exception cref="KioskRestrictedException">A kiosk tablet; only the person may agree, on their own device.</exception>
    Task AcceptAsync(CancellationToken ct = default);
}
