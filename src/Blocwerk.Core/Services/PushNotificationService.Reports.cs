// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>The report notice: to the wall's admins (their wall's reports) and to the app admins (all reports).</summary>
public sealed partial class PushNotificationService
{
    public Task NotifyContentReportedAsync(Guid wallId, IReadOnlyCollection<Guid> wallAdminIds, IReadOnlyCollection<Guid> appAdminIds) =>
        GuardAsync(nameof(NotifyContentReportedAsync), async db =>
        {
            // Names nothing that was reported and nobody: the queue shows that to whoever may see it.
            var wallName = await WallNameAsync(db, wallId);
            var gymId = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId && w.Kind == WallKind.Section).Select(w => w.GymId).FirstOrDefaultAsync();
            var body = $"Something on {wallName} was reported. Please have a look.";
            await SendToUsersAsync(
                wallAdminIds,
                new PushPayload(Title: "New report", Body: body, Url: gymId is { } gym ? $"/gyms/{gym}" : $"/walls/{wallId}/reports", Tag: $"report-{wallId}"),
                NotificationType.ContentReported);
            await SendToUsersAsync(
                appAdminIds,
                new PushPayload(Title: "New report", Body: body, Url: "/administration/reports", Tag: "report-admin"),
                NotificationType.ContentReported);
        });

    public Task NotifyGymReportedAsync(IReadOnlyCollection<Guid> appAdminIds) =>
        GuardAsync(nameof(NotifyGymReportedAsync), _ => SendToUsersAsync(
            appAdminIds,
            new PushPayload(Title: "New report", Body: "A gym was reported. Please have a look.", Url: "/administration/reports", Tag: "report-admin"),
            NotificationType.ContentReported));

    public Task NotifyAccessRequestedAsync(Guid wallId, string wallName, int waiting, IReadOnlyCollection<Guid> wallAdminIds) =>
        GuardAsync(nameof(NotifyAccessRequestedAsync), async _ =>
        {
            var who = waiting == 1 ? "1 person asked" : $"{waiting} people asked";
            await SendToUsersAsync(
                wallAdminIds,
                new PushPayload(Title: "Request to join", Body: $"{who} to join {wallName}.", Url: $"/walls/{wallId}", Tag: $"access-requests-{wallId}"),
                NotificationType.AccessRequested);
        });
}
