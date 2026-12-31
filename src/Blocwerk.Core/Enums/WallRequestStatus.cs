// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>Where a request for one more home wall stands. Stored as a number: never renumber.</summary>
public enum WallRequestStatus
{
    Pending = 0,
    Approved = 1,
    Declined = 2,
}
