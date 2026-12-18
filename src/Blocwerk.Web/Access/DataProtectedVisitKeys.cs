// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Public;
using Microsoft.AspNetCore.DataProtection;

namespace Blocwerk.Web.Access;

/// <summary>
/// <see cref="IVisitKeys"/> on ASP.NET Core data protection, the instance's own key ring (the one its cookies are sealed
/// with): there is no key to configure and none can be empty or a default. A token is the wall, the visit's random secret
/// and its expiry, encrypted and signed; it lives for <see cref="Lifetime"/>.
/// </summary>
public sealed class DataProtectedVisitKeys : IVisitKeys
{
    /// <summary>How long a visit's token is good for.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(4);

    private const string Purpose = "blocwerk.public.visit.v1";

    private readonly IDataProtector protector;
    private readonly TimeProvider clock;

    /// <summary>Initializes a new instance of the <see cref="DataProtectedVisitKeys"/> class.</summary>
    /// <param name="provider">The instance's data protection; required.</param>
    /// <param name="clock">The clock, for expiry.</param>
    public DataProtectedVisitKeys(IDataProtectionProvider provider, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(provider);
        protector = provider.CreateProtector(Purpose);
        this.clock = clock ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public string Issue(Guid wallId)
    {
        var key = VisitKey.New(wallId);
        var expires = clock.GetUtcNow().Add(Lifetime).ToUnixTimeSeconds();
        return protector.Protect($"{wallId:N}:{Convert.ToHexStringLower(key.ExportSecret())}:{expires}");
    }

    /// <inheritdoc />
    public VisitKey? Open(string? token, Guid wallId)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 1024)
        {
            return null;
        }

        string payload;
        try
        {
            payload = protector.Unprotect(token);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return null;
        }

        var parts = payload.Split(':');
        if (parts.Length != 3
            || !Guid.TryParseExact(parts[0], "N", out var wall) || wall != wallId
            || parts[1].Length != VisitKey.SecretBytes * 2
            || !long.TryParse(parts[2], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var expires)
            || clock.GetUtcNow().ToUnixTimeSeconds() >= expires)
        {
            return null;
        }

        try
        {
            return VisitKey.Restore(wall, Convert.FromHexString(parts[1]));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
