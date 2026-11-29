// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>
/// Somebody whose membership of a wall ended while they were its read-only guest. Joining again with an invite makes
/// them a guest again, so leaving is no way out of the role; only a wall admin lifts it. The row goes when they rejoin
/// (the membership then holds the role), and with the wall or the account.
/// </summary>
public class WallFormerGuest
{
    public Guid WallId { get; set; }

    public Wall Wall { get; set; } = null!;

    public Guid UserId { get; set; }

    public User User { get; set; } = null!;
}
