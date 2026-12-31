// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using System.Text;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining;

/// <summary>The secrets of guests and how they are found.</summary>
public static class TrainingGuests
{
    /// <summary>How long after the last visit a guest and their photos are kept.</summary>
    public static readonly TimeSpan KeptFor = TimeSpan.FromDays(30);

    public static string NewSecret() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    public static string Hash(string secret) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    public static async Task<TrainingGuest?> FindAsync(BlocwerkDbContext db, string? secret, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(secret))
        {
            return null;
        }

        var hash = Hash(secret);
        return await db.TrainingGuests.AsNoTracking().FirstOrDefaultAsync(g => g.SecretHash == hash, ct);
    }
}
