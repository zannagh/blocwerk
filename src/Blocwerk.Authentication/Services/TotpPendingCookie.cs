// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Authentication.Services;

/// <summary>The signed cookie between a right password and the authenticator's code (<see cref="TotpPending"/>).</summary>
internal static class TotpPendingCookie
{
    public const string Name = "bw_totp_pending";

    /// <summary>What the cookie's text is protected for.</summary>
    public const string Purpose = "Blocwerk.TotpPending.v1";

    /// <summary>The waiting sign-in: null when the cookie is absent, tampered, malformed or expired.</summary>
    public static TotpPending? Read(HttpRequest request, IDataProtector protector)
    {
        if (!request.Cookies.TryGetValue(Name, out var raw) || string.IsNullOrEmpty(raw))
        {
            return null;
        }

        try
        {
            return TotpPending.Read(protector.Unprotect(raw), DateTimeOffset.UtcNow);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
