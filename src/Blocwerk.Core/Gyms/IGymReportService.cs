// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>
/// The reports from a gym's sections, for its admins and moderators, never from a kiosk tablet. Reports about one of them go to
/// the app admins alone, and so do the reporter and the author of every report.
/// </summary>
public interface IGymReportService
{
    /// <summary>The reports, the latest first.</summary>
    /// <param name="gymId">The gym.</param>
    /// <param name="openOnly">Without the closed ones.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The reports.</returns>
    Task<IReadOnlyList<GymReportView>> ListAsync(Guid gymId, bool openOnly, CancellationToken ct = default);

    /// <summary>The open reports, the longest waiting first.</summary>
    /// <param name="gymId">The gym.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The reports.</returns>
    Task<IReadOnlyList<GymReportView>> OldestOpenAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>Closes a report and leaves the content.</summary>
    /// <param name="gymId">The gym.</param>
    /// <param name="reportId">The report.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when it is closed.</returns>
    Task DismissAsync(Guid gymId, Guid reportId, CancellationToken ct = default);

    /// <summary>
    /// Deletes the reported comment or clip, or archives the boulder, as others logged there, and closes every open report on it.
    /// Already gone is fine.
    /// </summary>
    /// <param name="gymId">The gym.</param>
    /// <param name="reportId">The report.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when it is gone.</returns>
    Task RemoveAsync(Guid gymId, Guid reportId, CancellationToken ct = default);
}
