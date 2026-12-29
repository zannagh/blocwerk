// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;

namespace Blocwerk.Web.AppApi;

/// <summary>
/// What a client says about itself in <c>X-Blocwerk-Client</c>: <c>ios/0.3.0 (contract 1.2.0)</c>, the platform, the
/// app's version and the API contract version it was built against.
/// </summary>
/// <param name="Platform">The platform, lower case.</param>
/// <param name="Contract">The contract version.</param>
public sealed partial record ClientContract(string Platform, Version Contract)
{
    /// <summary>The header. The website's offline queue sends it too, with the value <c>1</c>.</summary>
    public const string HeaderName = Controllers.RequireClientHeaderAttribute.HeaderName;

    /// <summary>Reads the header; null when it names no contract version.</summary>
    public static ClientContract? Parse(string? header)
    {
        var match = Pattern().Match(header ?? string.Empty);
        return match.Success && Version.TryParse(match.Groups["contract"].Value, out var contract)
            ? new ClientContract(match.Groups["platform"].Value.ToLowerInvariant(), contract)
            : null;
    }

    /// <summary>Whether the client's version lies before <paramref name="other"/>; patch versions do not count.</summary>
    public bool IsOlderThan(Version other) => (Contract.Major, Contract.Minor).CompareTo((other.Major, other.Minor)) < 0;

    [GeneratedRegex(@"^(?<platform>[A-Za-z]+)/\S{1,32} \(contract (?<contract>\d{1,4}\.\d{1,4}\.\d{1,4})\)$")]
    private static partial Regex Pattern();
}
