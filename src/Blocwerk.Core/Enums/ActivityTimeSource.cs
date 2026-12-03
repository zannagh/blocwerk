// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>What an activity's length is taken from, when nobody typed one.</summary>
public enum ActivityTimeSource
{
    /// <summary>The span from the first to the last logged item.</summary>
    Events = 0,

    /// <summary>The start and end of the live session(s) the climber ended.</summary>
    LiveSession = 1,

    /// <summary>A workout in Apple Health. Computed from the Health columns, never stored as the source.</summary>
    Health = 2,
}
