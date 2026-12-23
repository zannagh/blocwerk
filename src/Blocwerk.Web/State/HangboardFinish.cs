// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.State;

/// <summary>How finishing a hangboard session went.</summary>
public enum HangboardFinish
{
    /// <summary>Everything is saved.</summary>
    Done,

    /// <summary>Something could not be saved; the page still has it.</summary>
    Failed,

    /// <summary>The session was deleted elsewhere meanwhile.</summary>
    Gone,
}
