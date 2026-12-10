// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>Which Apple push gateway a device token belongs to. Stored as its integer value; never renumber.</summary>
public enum ApnsEnvironment
{
    /// <summary>App Store and TestFlight builds: <c>api.push.apple.com</c>.</summary>
    Production = 0,

    /// <summary>Builds run from Xcode (debug signing): <c>api.sandbox.push.apple.com</c>.</summary>
    Sandbox = 1,
}
