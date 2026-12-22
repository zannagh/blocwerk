// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>How a guest of a public wall is shown a person.</summary>
public enum GuestShowing
{
    /// <summary>Not at all: hidden, suspended, erased, no member any more, shared before and does not now, or a sharing member a block hides.</summary>
    LeftOut,

    /// <summary>Under this visit's made-up name: a member who never shared their info.</summary>
    MadeUp,

    /// <summary>As themselves: a member who shares their info.</summary>
    AsThemselves,
}
