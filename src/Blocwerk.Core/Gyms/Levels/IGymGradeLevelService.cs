// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Levels;

/// <summary>A gym's own grades, for the people who run it: the table, changing it, and switching it on and off.</summary>
public interface IGymGradeLevelService
{
    /// <summary>The gym's table and whether it is on.</summary>
    Task<GymGradeTable> GetAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>Which grades would change if the table were saved like this. Nothing is stored.</summary>
    Task<IReadOnlyList<GradeLevelChange>> PreviewAsync(Guid gymId, IReadOnlyList<GradeLevelRow> rows, CancellationToken ct = default);

    /// <summary>
    /// Saves the table. A level that is left out is retired when a boulder or a vote has it, else deleted. While the gym's grades are on,
    /// standing boulders with only a level follow its "counts as", and open votes move along.
    /// </summary>
    /// <param name="gymId">The gym.</param>
    /// <param name="rows">The offered levels, the easiest first.</param>
    /// <param name="seen">The <see cref="GymGradeTable.Stamp"/> of the table the change was made to.</param>
    /// <param name="ct">Cancellation.</param>
    Task<IReadOnlyList<GradeLevelChange>> SaveAsync(Guid gymId, IReadOnlyList<GradeLevelRow> rows, string seen, CancellationToken ct = default);

    /// <summary>The level and grade each standing boulder would get by switching on. Nothing is stored.</summary>
    /// <param name="gymId">The gym.</param>
    /// <param name="gradesAreExact">Whether the grades so far are the boulders' own, else only rough.</param>
    /// <param name="ct">Cancellation.</param>
    Task<IReadOnlyList<SwitchOnBoulder>> PreviewSwitchOnAsync(Guid gymId, bool gradesAreExact, CancellationToken ct = default);

    /// <summary>Switches the gym's grades on.</summary>
    /// <param name="gymId">The gym.</param>
    /// <param name="gradesAreExact">Whether the grades so far are the boulders' own, else only rough.</param>
    /// <param name="seen">The <see cref="GymGradeTable.Stamp"/> of the table as it was seen.</param>
    /// <param name="corrections">Single boulders that get another level than the fitting one, by boulder.</param>
    /// <param name="ct">Cancellation.</param>
    Task SwitchOnAsync(
        Guid gymId, bool gradesAreExact, string seen, IReadOnlyDictionary<Guid, Guid>? corrections = null, CancellationToken ct = default);

    /// <summary>Switches them off: grades and points stay, the levels rest.</summary>
    Task SwitchOffAsync(Guid gymId, CancellationToken ct = default);
}
