// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>Where a <see cref="Entities.GymRequest"/> stands. Stored as its number; append only.</summary>
public enum GymRequestStatus
{
    /// <summary>Waiting for an app admin.</summary>
    Pending = 0,

    /// <summary>Approved: the gym was created and the person who asked runs it.</summary>
    Approved = 1,

    /// <summary>Declined, with a reason the person reads.</summary>
    Declined = 2,

    /// <summary>Taken back by the person who asked.</summary>
    Withdrawn = 3,
}
