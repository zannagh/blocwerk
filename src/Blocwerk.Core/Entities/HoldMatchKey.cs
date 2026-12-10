// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>
/// How two typed names are told to be the same: letters and digits only, upper case. "Euro Holds", "EuroHolds" and
/// "euro-holds" share a key; "Euro Holds Ltd" does not and is left to an admin's merge.
/// </summary>
public static class HoldMatchKey
{
    /// <summary>The key of <paramref name="name"/>.</summary>
    /// <param name="name">The typed name.</param>
    /// <returns>Its letters and digits, upper case.</returns>
    public static string Of(string? name) =>
        string.Concat((name ?? string.Empty).Where(char.IsLetterOrDigit)).ToUpperInvariant();
}
