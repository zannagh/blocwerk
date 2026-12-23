// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Abstractions;

/// <summary>Whether the current request or circuit is somebody in the app or on the website.</summary>
public interface ICallerSide
{
    /// <summary>The side; null for a personal API key, a browser signed in with one, and work nobody asked for.</summary>
    SessionSide? Side { get; }
}
