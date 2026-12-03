// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

public interface ITrainingAccessService
{
    /// <summary>
    /// Whether the signed-in person sees Wall Training: switched on, or still holding projects. False, never an error,
    /// for a session that may not use it at all.
    /// </summary>
    Task<TrainingEntry> MineAsync(CancellationToken ct = default);

    /// <summary>Administrators only: the switched-on users, plus those whose name matches <paramref name="search"/>.</summary>
    Task<IReadOnlyList<TrainingUserRow>> ListUsersAsync(string? search, CancellationToken ct = default);

    /// <summary>Administrators only.</summary>
    Task SetEnabledAsync(Guid userId, bool enabled, CancellationToken ct = default);
}
