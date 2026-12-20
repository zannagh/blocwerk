// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>What kind of place a <see cref="Entities.Gym"/> is. Stored as its number; append only.</summary>
public enum GymKind
{
    /// <summary>An indoor gym.</summary>
    Gym = 0,

    /// <summary>An outdoor crag. Not offered yet: creating one is refused.</summary>
    Crag = 1,
}
