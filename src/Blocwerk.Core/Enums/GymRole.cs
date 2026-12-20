// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>What a <see cref="Entities.GymMember"/> may do. Climbers hold no role: nobody joins a gym to log in it.</summary>
public enum GymRole
{
    /// <summary>Maintains the gym and its roles, and is an admin of each of its walls.</summary>
    Admin = 0,

    /// <summary>A moderator of each of the gym's walls; changes neither the gym nor its roles.</summary>
    Moderator = 1,
}
