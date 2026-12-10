// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.Apns;

namespace Blocwerk.Core.Tests.Apns;

/// <summary>Shared bits of the APNs tests: a throwaway P-256 key, device keys and tokens, and a scripted Apple.</summary>
internal static class ApnsTestData
{
    /// <summary>A 64-character hex token made from <paramref name="seed"/>.</summary>
    public static string Token(int seed) => Convert.ToHexString(SHA256.HashData(BitConverter.GetBytes(seed))).ToLowerInvariant();

    /// <summary>A fresh .p8-style key, as PEM.</summary>
    public static string NewKeyPem()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return key.ExportPkcs8PrivateKeyPem();
    }

    /// <summary>APNs options with a working key.</summary>
    public static ApnsOptions ConfiguredOptions() =>
        new() { KeyId = "ABC123DEFG", TeamId = "TEAM123456", PrivateKey = NewKeyPem() };

    /// <summary>Adds a device key of <paramref name="user"/> (not saved).</summary>
    public static ApiKey AddDeviceKey(BlocwerkDbContext db, User user, DateTimeOffset? revokedAt = null, DateTimeOffset? expiresAt = null)
    {
        var key = new ApiKey
        {
            Name = "iPhone: test",
            UserId = user.Id,
            KeyHash = Guid.NewGuid().ToString("N"),
            Prefix = "bwk_test",
            IsDevice = true,
            AllowWrite = true,
            RevokedAt = revokedAt,
            ExpiresAt = expiresAt,
        };
        db.ApiKeys.Add(key);
        return key;
    }

    /// <summary>Adds a stored token for <paramref name="key"/> (not saved).</summary>
    public static ApnsDevice AddDevice(BlocwerkDbContext db, ApiKey key, int seed, string? instanceUrl = "https://blocwerk.test")
    {
        var device = new ApnsDevice
        {
            UserId = key.UserId,
            ApiKeyId = key.Id,
            Token = Token(seed),
            Environment = ApnsEnvironment.Production,
            InstanceUrl = instanceUrl,
        };
        db.ApnsDevices.Add(device);
        return device;
    }

    /// <summary>A client over <paramref name="handler"/> with a fresh key.</summary>
    public static (ApnsClient Client, ApnsProviderToken Token) Client(HttpMessageHandler handler, TimeProvider? clock = null)
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var token = new ApnsProviderToken(key, "ABC123DEFG", "TEAM123456", clock);
        return (new ApnsClient(new HttpClient(handler), token, ApnsOptions.DefaultTopic), token);
    }

    /// <summary>A job for <paramref name="device"/>.</summary>
    public static ApnsSendJob Job(Guid deviceId, string token, ApnsEnvironment environment = ApnsEnvironment.Production) =>
        new(deviceId, token, environment, """{"aps":{}}""", "tag-1");
}
