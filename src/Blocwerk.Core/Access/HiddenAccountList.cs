// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Access;

/// <summary>
/// The instance's hidden accounts (<c>Blocwerk:HiddenUsers</c>, env <c>BLOCWERK__HIDDENUSERS</c>): comma-separated login
/// usernames, case-insensitive, such as an app store review account. They use the app as anybody does and see their own
/// data; nobody else sees them or counts what they logged. Wall admins still see them in the members list, marked, so
/// they can remove them. Empty (the default) hides nobody.
/// </summary>
public sealed class HiddenAccountList
{
    /// <summary>The environment variable and, under the <c>Blocwerk</c> section, the configuration key.</summary>
    public const string Key = "HiddenUsers";

    public static readonly HiddenAccountList None = new(null);

    public HiddenAccountList(string? commaSeparated)
    {
        Logins = (commaSeparated ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(name => name.ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>The login usernames, lower-cased.</summary>
    public string[] Logins { get; }
}
