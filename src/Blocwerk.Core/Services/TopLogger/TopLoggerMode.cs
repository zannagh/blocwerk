// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.TopLogger;

/// <summary>Who on this instance may use the TopLogger import (<c>TopLogger:Mode</c>).</summary>
public enum TopLoggerMode
{
    /// <summary>Nobody: no profile tab, nothing connects or syncs. The default.</summary>
    Off,

    /// <summary>Every account.</summary>
    On,

    /// <summary>Only the accounts in <c>TopLogger:Users</c>.</summary>
    Listed,
}
