// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services;

/// <summary>The notices about requests for a gym.</summary>
public sealed partial class PushNotificationService
{
    public Task NotifyGymRequestedAsync(IReadOnlyCollection<Guid> appAdminIds) =>
        GuardAsync(nameof(NotifyGymRequestedAsync), async _ => await SendToUsersAsync(
            appAdminIds,
            new PushPayload(Title: "New gym request", Body: "Somebody asked for a gym. Please have a look.", Url: "/administration/gym-requests", Tag: "gym-requests"),
            NotificationType.GymRequests));

    public Task NotifyGymHandedOverAsync(Guid userId, Guid gymId) =>
        GuardAsync(nameof(NotifyGymHandedOverAsync), async _ => await SendToUsersAsync(
            [userId],
            new PushPayload(Title: "You run a gym now", Body: "A gym was handed over to you. Please have a look.", Url: $"/gyms/{gymId}", Tag: $"gym-request-{gymId}"),
            NotificationType.GymRequests));

    public Task NotifyGymRequestAnsweredAsync(Guid userId, Guid? gymId) =>
        GuardAsync(nameof(NotifyGymRequestAnsweredAsync), async _ => await SendToUsersAsync(
            [userId],
            gymId is { } id
                ? new PushPayload(Title: "Your gym was added", Body: "The gym you suggested is here now, and you run it.", Url: $"/gyms/{id}", Tag: $"gym-request-{id}")
                : new PushPayload(Title: "Your gym request", Body: "The gym you suggested was not added. The reason is in the app.", Url: "/gyms/suggest", Tag: "gym-request"),
            NotificationType.GymRequests));
}
