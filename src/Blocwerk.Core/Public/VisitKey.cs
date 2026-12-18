// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;

namespace Blocwerk.Core.Public;

/// <summary>
/// The key of one visit to a public wall: a random nonce made for a page load or a stream, never stored and never tied
/// to an account. The names and avatar handles a visitor is shown are derived from it (<see cref="VisitorIdentities"/>),
/// so they differ on the next visit and cannot be mapped back to a person.
/// </summary>
/// <param name="Value">32 lowercase hex characters.</param>
public readonly record struct VisitKey(string Value)
{
    private const int Bytes = 16;

    /// <summary>A fresh key.</summary>
    /// <returns>A random key.</returns>
    public static VisitKey New() => new(Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(Bytes)));

    /// <summary>The key a visitor sent back, or null when it is not one.</summary>
    /// <param name="value">The text from the route.</param>
    /// <returns>The key, or null.</returns>
    public static VisitKey? TryParse(string? value) =>
        value is { Length: Bytes * 2 } && value.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f')) ? new VisitKey(value) : null;

    /// <summary>The keyed hash of <paramref name="purpose"/> and <paramref name="userId"/> under this visit.</summary>
    /// <param name="purpose">What the hash is for, so a name and a handle of one person do not share bytes.</param>
    /// <param name="userId">The person.</param>
    /// <returns>32 bytes.</returns>
    internal byte[] Hash(string purpose, Guid userId) =>
        HMACSHA256.HashData(Convert.FromHexString(Value), System.Text.Encoding.UTF8.GetBytes($"{purpose}:{userId:N}"));
}
