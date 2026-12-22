// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Authentication.Services;

/// <summary>Whether a browser session still counts.</summary>
public enum BrowserSessionVerdict
{
    /// <summary>It does.</summary>
    Live,

    /// <summary>The person signed out everywhere after it began.</summary>
    Ended,

    /// <summary>Its account is deleted, suspended or merged away.</summary>
    AccountGone,
}
