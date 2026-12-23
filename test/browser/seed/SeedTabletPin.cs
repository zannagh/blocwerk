// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// The tablet wall (Kit's), for pairing a tablet and picking a member with a PIN (kiosk-pairing.spec). Wrong PINs pause a
/// member on the server, so each engine and each retry has a member of its own. No other spec touches this wall.
/// </summary>
internal static class SeedTabletPin
{
    /// <summary>Two engines with one retry each.</summary>
    public const int Members = 4;

    private const string Pin = "4711";

    public static SeededTablet Add(BlocwerkDbContext db, Guid wallId, IReadOnlyList<User> members)
    {
        foreach (var member in members)
        {
            db.WallMembers.Add(new WallMember
            {
                WallId = wallId, UserId = member.Id, Role = WallRole.Member, KioskConsentedAt = DateTimeOffset.UtcNow,
                KioskPinHash = new PasswordService().Hash(Pin), KioskPinLength = Pin.Length,
            });
        }

        return new SeededTablet(wallId, Pin, members.Select(m => new SeededUser(m.Id, m.DisplayName)).ToList());
    }
}
