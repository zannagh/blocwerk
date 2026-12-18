// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>
/// Issues and opens the tokens visitors carry for a visit to a public wall. A token is sealed with the instance's own
/// keys: the visitor cannot read the visit's secret out of it, cannot make one, and one that is unknown, malformed,
/// expired or for another wall opens nothing.
/// </summary>
public interface IVisitKeys
{
    /// <summary>A new visit to <paramref name="wallId"/>: its sealed token, valid for a few hours.</summary>
    /// <param name="wallId">The public wall.</param>
    /// <returns>The token to hand to the visitor.</returns>
    string Issue(Guid wallId);

    /// <summary>The visit a token stands for, or null for every token that is not a live visit to <paramref name="wallId"/>.</summary>
    /// <param name="token">The token from the route.</param>
    /// <param name="wallId">The wall in the route.</param>
    /// <returns>The visit, or null.</returns>
    VisitKey? Open(string? token, Guid wallId);
}
