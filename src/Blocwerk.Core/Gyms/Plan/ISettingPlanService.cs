// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Plan;

/// <summary>Setting a gym's plan. Only who runs the gym may.</summary>
public interface ISettingPlanService
{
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
