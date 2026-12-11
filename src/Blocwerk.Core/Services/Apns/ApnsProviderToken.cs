// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;

namespace Blocwerk.Core.Services.Apns;

/// <summary>
/// The provider token APNs expects in <c>authorization: bearer</c>: a JWT signed with ES256 by the APNs key, header
/// <c>{alg, kid}</c>, claims <c>{iss: team id, iat}</c>. Apple refuses tokens refreshed more often than every 20 minutes
/// and expires them after an hour, so one is kept for 50 minutes and made again then, or at once after Apple answered
/// ExpiredProviderToken (<see cref="Invalidate"/>). Thread-safe.
/// </summary>
public sealed class ApnsProviderToken : IDisposable
{
    /// <summary>How long a token is reused.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(50);

    private readonly ECDsa key;
    private readonly string keyId;
    private readonly string teamId;
    private readonly TimeProvider clock;
    private readonly Lock gate = new();
    private string? current;
    private DateTimeOffset madeAt;

    public ApnsProviderToken(ECDsa key, string keyId, string teamId, TimeProvider? clock = null)
    {
        this.key = key;
        this.keyId = keyId.Trim();
        this.teamId = teamId.Trim();
        this.clock = clock ?? TimeProvider.System;
    }

    /// <summary>The token to send now.</summary>
    public string Get()
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            if (current is null || now - madeAt >= Lifetime)
            {
                current = Make(now);
                madeAt = now;
            }

            return current;
        }
    }

    /// <summary>
    /// Drops the kept token, so the next <see cref="Get"/> makes a fresh one, but only while it is still
    /// <paramref name="stale"/>: concurrent sends refused with the same token renew it once, not each (Apple answers
    /// TooManyProviderTokenUpdates to tokens made in quick succession).
    /// </summary>
    public void Invalidate(string? stale)
    {
        lock (gate)
        {
            if (current == stale)
            {
                current = null;
            }
        }
    }

    public void Dispose() => key.Dispose();

    private string Make(DateTimeOffset now)
    {
        var header = Base64UrlEncoder.Encode(JsonSerializer.SerializeToUtf8Bytes(new { alg = "ES256", kid = keyId }));
        var claims = Base64UrlEncoder.Encode(JsonSerializer.SerializeToUtf8Bytes(new { iss = teamId, iat = now.ToUnixTimeSeconds() }));
        var signingInput = $"{header}.{claims}";

        // ES256 is the raw r|s pair (IEEE P1363), which is what ECDsa.SignData returns by default.
        var signature = key.SignData(Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256);
        return $"{signingInput}.{Base64UrlEncoder.Encode(signature)}";
    }
}
