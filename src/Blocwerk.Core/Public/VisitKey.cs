// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using System.Text;

namespace Blocwerk.Core.Public;

/// <summary>
/// One visit to one public wall, as the server knows it: the wall and a random secret the server made for the visit.
/// The visitor never holds this, only a sealed token of it (<see cref="IVisitKeys"/>), so they cannot choose the secret,
/// read it, keep it past its expiry or use it on another wall. The names and avatar handles a visit is shown are keyed
/// hashes under that secret (<see cref="VisitorIdentities"/>): knowing a user id is of no use without it.
/// </summary>
public sealed class VisitKey
{
    /// <summary>The length of a visit's secret, in bytes.</summary>
    public const int SecretBytes = 32;

    private readonly byte[] secret;

    private VisitKey(Guid wallId, byte[] secret)
    {
        WallId = wallId;
        this.secret = secret;
    }

    /// <summary>Gets the wall the visit is to.</summary>
    public Guid WallId { get; }

    /// <summary>Gets a short name of this visit for a cache: a hash of its secret, not the secret.</summary>
    public string CacheName => Convert.ToHexStringLower(SHA256.HashData(secret).AsSpan(0, 16));

    /// <summary>A visit to <paramref name="wallId"/> with a fresh random secret.</summary>
    /// <param name="wallId">The wall.</param>
    /// <returns>The visit's key.</returns>
    public static VisitKey New(Guid wallId) => new(wallId, RandomNumberGenerator.GetBytes(SecretBytes));

    /// <summary>The visit a sealed token named.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="secret">The visit's secret, exactly <see cref="SecretBytes"/> bytes.</param>
    /// <returns>The key.</returns>
    /// <exception cref="ArgumentException">The secret has the wrong length.</exception>
    public static VisitKey Restore(Guid wallId, byte[] secret) =>
        secret.Length == SecretBytes ? new VisitKey(wallId, secret) : throw new ArgumentException("A visit's secret is 32 bytes.", nameof(secret));

    /// <summary>The secret, for sealing it into a token. Never sent as it is.</summary>
    /// <returns>A copy of the secret.</returns>
    public byte[] ExportSecret() => (byte[])secret.Clone();

    /// <summary>The keyed hash of the wall, <paramref name="purpose"/>, <paramref name="userId"/> and a counter under this visit's secret.</summary>
    /// <param name="purpose">What the hash is for, so a name and a handle of one person share no bytes.</param>
    /// <param name="userId">The person.</param>
    /// <param name="attempt">0 first; raised to get another value for the same person (a name that was taken).</param>
    /// <returns>32 bytes.</returns>
    internal byte[] Hash(string purpose, Guid userId, int attempt = 0) =>
        HMACSHA256.HashData(secret, Encoding.UTF8.GetBytes($"{WallId:N}|{purpose}|{userId:N}|{attempt}"));
}
