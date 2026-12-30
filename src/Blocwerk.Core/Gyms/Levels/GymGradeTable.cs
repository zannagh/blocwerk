// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Gyms.Levels;

/// <summary>A gym's table of levels.</summary>
/// <param name="IsOn">Whether the gym grades in them.</param>
/// <param name="Levels">The offered levels, the easiest first, then the retired ones.</param>
public sealed record GymGradeTable(bool IsOn, IReadOnlyList<GymGradeLevel> Levels)
{
    /// <summary>The levels boulders and votes have: one of these that is left out is retired, any other is deleted.</summary>
    public IReadOnlySet<Guid> Used { get; init; } = new HashSet<Guid>();

    /// <summary>What was read, to send with a change: it is refused when somebody else changed the table meanwhile.</summary>
    public string Stamp => string.Join(
        '|', Levels.Select(l => $"{l.Id}:{l.Position}:{l.Name}:{l.From}:{l.To}:{l.CountsAs}:{l.IsRetired}").Prepend(IsOn ? "on" : "off"));
}
