// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Sessions;

/// <summary>A change of a past session with a tick in a gym section that is closed now. Nothing was written.</summary>
/// <param name="section">The section's name.</param>
public sealed class PastSessionSectionClosedException(string section)
    : InvalidOperationException(For(section))
{
    /// <summary>What the climber is told.</summary>
    /// <param name="section">The section's name.</param>
    /// <returns>The sentence.</returns>
    public static string For(string section) => $"A climb of this session is in {section}, which is closed now. Nothing was changed.";
}
