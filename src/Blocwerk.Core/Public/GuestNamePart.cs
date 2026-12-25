// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>The names of <see cref="GuestNamePool"/> that are given around one wall (<see cref="GuestNameParts"/>).</summary>
/// <param name="First">The first names.</param>
/// <param name="Last">The surnames.</param>
/// <param name="Real">The folded parts of the real names around all walls that share this part (<see cref="NameFolding"/>).</param>
public sealed record GuestNamePart(IReadOnlyList<string> First, IReadOnlyList<string> Last, IReadOnlySet<string> Real)
{
    /// <summary>Gets the whole pool: only where no made-up name is shown to anybody.</summary>
    internal static GuestNamePart Whole { get; } = new(GuestNamePool.First, GuestNamePool.Last, new HashSet<string>());
}
