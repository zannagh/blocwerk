// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Configuration;

/// <summary>
/// The walls whose editor has the new face (<c>Blocwerk:NewEditorWalls</c>, env <c>BLOCWERK__NEWEDITORWALLS</c>): wall
/// ids separated by commas, or <c>all</c>. Empty by default. Temporary: it goes when the new editor is on for everybody.
/// </summary>
public sealed class NewWallEditorWalls
{
    /// <summary>The key in the <c>Blocwerk</c> section.</summary>
    public const string Key = "NewEditorWalls";

    /// <summary>The environment variable.</summary>
    public const string EnvironmentVariable = "BLOCWERK__NEWEDITORWALLS";

    /// <summary>The entry that stands for every wall, and for the editor of training labels, which belongs to no wall.</summary>
    public const string All = "all";

    private readonly bool all;
    private readonly HashSet<Guid> walls;

    private NewWallEditorWalls(bool all, HashSet<Guid> walls)
    {
        this.all = all;
        this.walls = walls;
    }

    /// <summary>Gets the setting of an instance where every wall keeps today's editor.</summary>
    public static NewWallEditorWalls None { get; } = new(false, []);

    /// <summary>Reads the setting. An entry that is neither an id nor <c>all</c> stops the start.</summary>
    /// <param name="section">The <c>Blocwerk</c> configuration section.</param>
    /// <returns>The walls with the new editor.</returns>
    /// <exception cref="InvalidOperationException">An entry is neither a wall id nor <c>all</c>.</exception>
    public static NewWallEditorWalls Read(IConfigurationSection section) =>
        Of(ConfigurationLists.Read(section, Key, EnvironmentVariable));

    /// <summary>The setting for the given entries.</summary>
    /// <param name="entries">Wall ids, or <c>all</c>.</param>
    /// <returns>The walls with the new editor.</returns>
    /// <exception cref="InvalidOperationException">An entry is neither a wall id nor <c>all</c>.</exception>
    public static NewWallEditorWalls Of(IEnumerable<string> entries)
    {
        var all = false;
        var walls = new HashSet<Guid>();
        foreach (var entry in entries)
        {
            if (string.Equals(entry, All, StringComparison.OrdinalIgnoreCase))
            {
                all = true;
            }
            else if (Guid.TryParse(entry, out var wall))
            {
                walls.Add(wall);
            }
            else
            {
                throw new InvalidOperationException($"{EnvironmentVariable}: '{entry}' is neither a wall id nor '{All}'.");
            }
        }

        return new NewWallEditorWalls(all, walls);
    }

    /// <summary>Whether this wall's editor has the new face.</summary>
    /// <param name="wallId">The id the editor works under: a wall's, or a training project's, which only <c>all</c> covers. Null like the latter.</param>
    /// <returns>True for the new face.</returns>
    public bool Has(Guid? wallId) => all || (wallId is { } id && walls.Contains(id));
}
