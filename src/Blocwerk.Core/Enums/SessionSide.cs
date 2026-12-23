// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>Where somebody ended a session: exactly one iPhone may save it to Apple Health, and has to know whose it is.</summary>
public enum SessionSide
{
    /// <summary>In the app, on a linked phone.</summary>
    App = 1,

    /// <summary>On the website or on a wall's tablet.</summary>
    Web = 2,
}
