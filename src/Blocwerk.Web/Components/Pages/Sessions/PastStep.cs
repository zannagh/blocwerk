// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Pages.Sessions;

/// <summary>The steps of logging a past session, before it is open.</summary>
internal enum PastStep
{
    /// <summary>When it started and how long it lasted.</summary>
    When,

    /// <summary>Gym, home wall or grades only.</summary>
    Where,

    /// <summary>Which gym.</summary>
    PickGym,

    /// <summary>Which home wall.</summary>
    PickWall,
}
