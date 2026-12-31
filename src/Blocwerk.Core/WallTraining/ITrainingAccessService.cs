// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.WallTraining;

public interface ITrainingAccessService
{
    /// <summary>
    /// Whether the signed-in person sees Wall Training: switched on, or still holding projects. False, never an error,
    /// for a session that may not use it at all.
    /// </summary>
    Task<TrainingEntry> MineAsync(CancellationToken ct = default);

    /// <summary>Administrators only: who the instance is open to.</summary>
    Task<TrainingAccessLevel> LevelAsync(CancellationToken ct = default);

    /// <summary>Administrators only. People switched off stay off at every level.</summary>
    Task SetLevelAsync(TrainingAccessLevel level, CancellationToken ct = default);

    /// <summary>
    /// Records that the signed-in person read the notice in this version. Refused while Wall Training is off for them, and
    /// for any other than the current version: that text has to be shown again.
    /// </summary>
    Task ReadNoticeAsync(int version, CancellationToken ct = default);

    /// <summary>Administrators only: the users switched on or off, plus those whose name matches <paramref name="search"/>.</summary>
    Task<IReadOnlyList<TrainingUserRow>> ListUsersAsync(string? search, CancellationToken ct = default);

    /// <summary>
    /// Administrators only. Off is kept as an answer of its own: it stays off when the instance is opened to everybody.
    /// </summary>
    Task SetEnabledAsync(Guid userId, bool enabled, CancellationToken ct = default);

    /// <summary>Administrators only: what all training photos take together, and the limit.</summary>
    Task<TrainingTotal> TotalAsync(CancellationToken ct = default);
}
