// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Plan;

/// <summary>A gym's setting plan. Who reads the gym reads it; only who runs the gym changes it.</summary>
public interface ISettingPlanService
{
    /// <summary>
    /// The plan of a gym; null when the caller does not read the gym. A suggested day is worked out only when asked for, as
    /// it takes the whole history of resets.
    /// </summary>
    Task<GymSettingPlan?> ReadAsync(Guid gymId, bool suggest = false, CancellationToken ct = default);

    /// <summary>The closed sections that still have a date, for who runs the gym; empty for anybody else.</summary>
    Task<IReadOnlyList<SectionPlanView>> ReadClosedAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>
    /// Sets the day of the next reset for sections of the gym. A time zone is taken with it and stays the gym's; without
    /// one the gym must have one already. Answers the other sections whose date the new zone would have put in the
    /// past: their date is taken off instead.
    /// </summary>
    Task<IReadOnlyList<Guid>> SetAsync(
        Guid gymId, IReadOnlyCollection<Guid> sectionIds, DateOnly day, TimeOnly? finishBy = null, string? timeZoneId = null,
        CancellationToken ct = default);

    /// <summary>Takes the date off sections of the gym.</summary>
    Task ClearAsync(Guid gymId, IReadOnlyCollection<Guid> sectionIds, CancellationToken ct = default);

    /// <summary>Sets by when the gym usually has finished setting; null for the default.</summary>
    Task SetUsualFinishAsync(Guid gymId, TimeOnly? finishBy, CancellationToken ct = default);
}
