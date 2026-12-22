// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>Who took a boulder in a gym's section down. Stored as its number; the higher one wins.</summary>
public enum BoulderTakeDown
{
    /// <summary>The people who run the gym, after a report or with everything somebody barred had added. They can bring it back.</summary>
    ByGym = 1,

    /// <summary>An app admin, after a report. Only an app admin can bring it back.</summary>
    ByAppAdmin = 2,
}
