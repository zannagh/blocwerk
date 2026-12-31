// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services;

/// <summary>
/// Reports of content on a wall, and the admins' queues. A report goes to the wall's admins (unless it is about one of
/// them) and to the app admins, by push and, when mail is set up, by e-mail to the operator. Wall admins never see who
/// reported; app admins do. A <c>wallId</c> on the queue calls means "as an admin of that wall"; null means "as an
/// administrator of the installation".
/// </summary>
public interface IContentReportService
{
    /// <summary>
    /// Files a report as the signed-in person. Returns their open report on the same thing instead of a second one.
    /// </summary>
    /// <exception cref="UserFacingException">A bad request: unknown kind or reason, a note too long, their own content.</exception>
    /// <exception cref="InvalidOperationException">"Content not found": the reporter cannot see it.</exception>
    /// <exception cref="ContentReportLimitException">Too many reports in the last 24 hours.</exception>
    /// <exception cref="KioskRestrictedException">A kiosk tablet; reporting needs the person's own account.</exception>
    Task<ContentReport> FileAsync(ContentReportRequest request, CancellationToken ct = default);

    /// <summary>
    /// Files the app admins' note that the signed-in person blocked <paramref name="blockedUserId"/>, on a wall they
    /// share. Only app admins see it. Returns the person's open report on them instead of a second one, and null when
    /// the two share no such wall. No daily limit: the block service calls it, not the person.
    /// </summary>
    Task<ContentReport?> FileBlockAsync(Guid blockedUserId, Guid wallId, CancellationToken ct = default);

    /// <summary>The reports for <paramref name="wallId"/>'s admins (or all, for an app admin when null), newest first.</summary>
    /// <exception cref="UnauthorizedAccessException">The caller is not an admin of the wall (or of the installation).</exception>
    Task<IReadOnlyList<ContentReportView>> ListAsync(Guid? wallId, bool openOnly, CancellationToken ct = default);

    /// <summary>How many open reports <see cref="ListAsync"/> would show, counted without reading them.</summary>
    /// <exception cref="UnauthorizedAccessException">The caller is not an admin of the wall (or of the installation).</exception>
    /// <summary>As <see cref="ListAsync"/> for the open ones, the longest waiting first.</summary>
    Task<IReadOnlyList<ContentReportView>> OldestOpenAsync(Guid? wallId, CancellationToken ct = default);

    Task<int> CountOpenAsync(Guid? wallId, CancellationToken ct = default);

    /// <summary>Closes a report without action.</summary>
    /// <exception cref="InvalidOperationException">"Report not found", also for one the caller may not see.</exception>
    Task<ContentReportView> DismissAsync(Guid? wallId, Guid reportId, CancellationToken ct = default);

    /// <summary>
    /// Removes the reported comment, beta video or gallery photo (already gone is fine) and closes every open report on
    /// it. For a boulder or a person nothing is deleted: the admin has edited the boulder or removed the member.
    /// </summary>
    /// <exception cref="InvalidOperationException">"Report not found", also for one the caller may not see.</exception>
    Task<ContentReportView> RemoveAsync(Guid? wallId, Guid reportId, CancellationToken ct = default);
}
