// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>The notice about a gym's setting plan.</summary>
public sealed partial class PushNotificationService
{
    public Task NotifyResetTomorrowAsync(Guid gymId, Guid sectionId, string section, int boulders, IReadOnlyCollection<Guid> adminIds) =>
        GuardAsync(nameof(NotifyResetTomorrowAsync), async db =>
        {
            var gym = await db.Gyms.IgnoreQueryFilters().Where(g => g.Id == gymId).Select(g => g.Name).FirstOrDefaultAsync() ?? "your gym";
            var goes = boulders == 1 ? "1 boulder goes" : $"{boulders} boulders go";
            await SendToUsersAsync(
                adminIds,
                new PushPayload(
                    Title: $"Tomorrow: {section} is reset",
                    Body: $"{gym}: {goes} to the archive.",
                    Url: $"/gyms/{gymId}/sections/{sectionId}",
                    Tag: $"reset-{sectionId}"),
                NotificationType.SettingPlan);
        });
}
