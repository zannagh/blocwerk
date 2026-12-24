// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Blocwerk.Authentication.Apple;

/// <summary>Encrypts Apple's user id and refresh token together for <see cref="Core.Entities.AppleGrant.Protected"/>.</summary>
/// <remarks>The persisted DataProtection key ring, as for the TopLogger tokens, with a purpose of its own.</remarks>
public sealed class AppleGrantProtector(IDataProtectionProvider protection)
{
    private const string Purpose = "blocwerk.apple-grant";

    private readonly IDataProtector protector = protection.CreateProtector(Purpose);

    /// <summary>The two as one encrypted text.</summary>
    public string Protect(string subject, string refreshToken) => protector.Protect($"{subject}\n{refreshToken}");

    /// <summary>The two again, or null when the key ring was lost or the text is damaged.</summary>
    public (string Subject, string RefreshToken)? Unprotect(string text)
    {
        try
        {
            var parts = protector.Unprotect(text).Split('\n', 2);
            return parts.Length == 2 ? (parts[0], parts[1]) : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
