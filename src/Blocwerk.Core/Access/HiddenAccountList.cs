// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Access;

/// <summary>
/// The instance's hidden accounts (<c>Blocwerk:HiddenUserIds</c>, env <c>BLOCWERK__HIDDENUSERIDS</c>): comma-separated
/// user ids, such as an app store review account's. By id, which nobody can change or claim, so no rename hides or
/// unhides anyone. They use the app as anybody does and see their own data; nobody else sees them or counts what they
/// logged. Wall admins still see them in the members list, marked, so they can remove them. Empty (the default) hides
/// nobody. An entry that is not a user id stops the start: skipping it would show the account to everyone unnoticed.
/// </summary>
public sealed class HiddenAccountList
{
    /// <summary>The configuration key, under the <c>Blocwerk</c> section.</summary>
    public const string Key = "HiddenUserIds";

    /// <summary>The environment variable.</summary>
    public const string EnvironmentVariable = "BLOCWERK__HIDDENUSERIDS";

    public static readonly HiddenAccountList None = new(null);

    public HiddenAccountList(string? commaSeparated)
    {
        Ids = (commaSeparated ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Parse)
            .Distinct()
            .ToArray();
    }

    /// <summary>The hidden accounts' user ids.</summary>
    public Guid[] Ids { get; }

    private static Guid Parse(string entry) =>
        Guid.TryParse(entry, out var id) && id != Guid.Empty
            ? id
            : throw new InvalidOperationException($"{EnvironmentVariable}: '{entry}' is not a user id.");
}
