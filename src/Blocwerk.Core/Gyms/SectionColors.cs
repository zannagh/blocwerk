// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Holds;

namespace Blocwerk.Core.Gyms;

/// <summary>The colours a boulder in a section can have: those of the holds, and "several" for a mixed one.</summary>
public static class SectionColors
{
    /// <summary>The key of a boulder with holds of more than one colour.</summary>
    public const string Several = "several";

    /// <summary>Gets the keys, in the order a picker offers them.</summary>
    public static IReadOnlyList<string> Keys { get; } = [.. HoldPalette.All.Select(c => c.Key), Several];

    /// <summary>What a colour is called; also the name of a boulder that was given none.</summary>
    /// <param name="key">One of <see cref="Keys"/>.</param>
    /// <returns>Its name.</returns>
    public static string Name(string key) => key == Several ? "Several colours" : HoldPalette.DisplayName(key);
}
