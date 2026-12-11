// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Access;

/// <summary>
/// The instance's demo wall (<c>Blocwerk:DemoWallId</c>, env <c>BLOCWERK__DEMOWALLID</c>): one wall id, or empty for
/// no demo. <c>GET /api/v1/demo</c> answers only when that wall is also marked <see cref="Entities.Wall.IsDemo"/>, so a
/// wrong id never publishes a real wall's share token. A value that is not a wall id stops the start, as a wrong hidden
/// account id does: skipping it would turn the demo off without anybody noticing.
/// </summary>
public static class DemoWallSetting
{
    /// <summary>The configuration key, under the <c>Blocwerk</c> section.</summary>
    public const string Key = "DemoWallId";

    /// <summary>The environment variable.</summary>
    public const string EnvironmentVariable = "BLOCWERK__DEMOWALLID";

    /// <summary>The configured demo wall's id; null when the value is empty.</summary>
    /// <param name="value">The raw setting.</param>
    /// <returns>The id, or null for no demo.</returns>
    public static Guid? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return Guid.TryParse(value.Trim(), out var id) && id != Guid.Empty
            ? id
            : throw new InvalidOperationException($"{EnvironmentVariable}: '{value}' is not a wall id.");
    }
}
