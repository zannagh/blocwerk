// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>The notices about requests for a gym.</summary>
public sealed partial class PushNotificationService
{
    public Task NotifyGymRequestedAsync(IReadOnlyCollection<Guid> appAdminIds) =>
        GuardAsync(nameof(NotifyGymRequestedAsync), async _ => await SendToUsersAsync(
            appAdminIds,
            new PushPayload(Title: "New gym request", Body: "Somebody asked for a gym. Please have a look.", Url: "/administration/gym-requests", Tag: "gym-requests"),
            NotificationType.GymRequests));

    public Task NotifyGymAddedAsync(IReadOnlyCollection<Guid> appAdminIds, Guid gymId) =>
        GuardAsync(nameof(NotifyGymAddedAsync), async _ => await SendToUsersAsync(
            appAdminIds,
            new PushPayload(Title: "New gym", Body: "Somebody added a gym. Please have a look.", Url: $"/gyms/{gymId}", Tag: $"gym-added-{gymId}"),
            NotificationType.GymRequests));

    public Task NotifyWallRequestedAsync(IReadOnlyCollection<Guid> appAdminIds) =>
        GuardAsync(nameof(NotifyWallRequestedAsync), async _ => await SendToUsersAsync(
            appAdminIds,
            new PushPayload(Title: "New wall request", Body: "Somebody asked for another wall of their own. Please have a look.", Url: "/administration/gym-requests", Tag: "wall-requests"),
            NotificationType.GymRequests));

    public Task NotifyWallRequestAnsweredAsync(Guid userId, bool approved) =>
        GuardAsync(nameof(NotifyWallRequestAnsweredAsync), async _ => await SendToUsersAsync(
            [userId],
            approved
                ? new PushPayload(Title: "You can add another wall", Body: "Your request was approved.", Url: "/walls/create", Tag: "wall-request")
                : new PushPayload(Title: "Your wall request", Body: "Your request was declined. The reason is in the app.", Url: "/walls/create", Tag: "wall-request"),
            NotificationType.GymRequests));

    public Task NotifyGymClaimedAsync(IReadOnlyCollection<Guid> appAdminIds) =>
        GuardAsync(nameof(NotifyGymClaimedAsync), async _ => await SendToUsersAsync(
            appAdminIds,
            new PushPayload(Title: "New gym claim", Body: "Somebody asked to maintain a gym. Please have a look.", Url: "/administration/gym-requests", Tag: "gym-claims"),
            NotificationType.GymRequests));

    public Task NotifyGymClaimAnsweredAsync(Guid userId, Guid? gymId) =>
        GuardAsync(nameof(NotifyGymClaimAnsweredAsync), async _ => await SendToUsersAsync(
            [userId],
            gymId is { } id
                ? new PushPayload(Title: "You maintain a gym now", Body: "Your claim was approved.", Url: $"/gyms/{id}", Tag: $"gym-claim-{id}")
                : new PushPayload(Title: "Your gym claim", Body: "Your claim was declined. The reason is in the app.", Url: "/gyms", Tag: "gym-claim"),
            NotificationType.GymRequests));

    public Task NotifyGymHandedOverAsync(Guid userId, Guid gymId) =>
        GuardAsync(nameof(NotifyGymHandedOverAsync), async _ => await SendToUsersAsync(
            [userId],
            new PushPayload(Title: "You run a gym now", Body: "A gym was handed over to you. Please have a look.", Url: $"/gyms/{gymId}", Tag: $"gym-request-{gymId}"),
            NotificationType.GymRequests));

    public Task NotifyGymRoleEndedAsync(Guid gymId, IReadOnlyCollection<Guid> userIds) =>
        GuardAsync(nameof(NotifyGymRoleEndedAsync), async db =>
        {
            var gym = await db.Gyms.IgnoreQueryFilters().Where(g => g.Id == gymId).Select(g => g.Name).FirstOrDefaultAsync() ?? "a gym";
            await SendToUsersAsync(
                userIds,
                new PushPayload(
                    Title: "Your role in a gym ended",
                    Body: $"You no longer help run {gym}. Questions: {BlocwerkContact.Email}",
                    Url: $"/gyms/{gymId}",
                    Tag: $"gym-role-{gymId}"),
                NotificationType.GymRequests);
        });

    public Task NotifyGymDemotedAsync(Guid gymId, IReadOnlyCollection<Guid> userIds) =>
        GuardAsync(nameof(NotifyGymDemotedAsync), async db =>
        {
            var gym = await db.Gyms.IgnoreQueryFilters().Where(g => g.Id == gymId).Select(g => g.Name).FirstOrDefaultAsync() ?? "a gym";
            await SendToUsersAsync(
                userIds,
                new PushPayload(
                    Title: "Your role in a gym changed",
                    Body: $"You are a moderator of {gym} now: it was handed over. Questions: {BlocwerkContact.Email}",
                    Url: $"/gyms/{gymId}",
                    Tag: $"gym-role-{gymId}"),
                NotificationType.GymRequests);
        });

    public Task NotifyManyArchivedAsync(Guid gymId, Guid boulderId, int boulders, IReadOnlyCollection<Guid> teamIds) =>
        GuardAsync(nameof(NotifyManyArchivedAsync), async db =>
        {
            var gym = await db.Gyms.IgnoreQueryFilters().Where(g => g.Id == gymId).Select(g => g.Name).FirstOrDefaultAsync() ?? "your gym";
            await SendToUsersAsync(
                teamIds,
                new PushPayload(
                    Title: "Many boulders marked as gone",
                    Body: $"One climber marked {boulders} boulders in {gym} as gone within a day. Please have a look.",
                    Url: $"/gyms/{gymId}/boulders/{boulderId}",
                    Tag: $"many-archived-{gymId}"),
                NotificationType.ContentReported);
        });

    public Task NotifyGymRequestAnsweredAsync(Guid userId, Guid? gymId) =>
        GuardAsync(nameof(NotifyGymRequestAnsweredAsync), async _ => await SendToUsersAsync(
            [userId],
            gymId is { } id
                ? new PushPayload(Title: "Your gym was added", Body: "The gym you suggested is here now, and you run it.", Url: $"/gyms/{id}", Tag: $"gym-request-{id}")
                : new PushPayload(Title: "Your gym request", Body: "The gym you suggested was not added. The reason is in the app.", Url: "/gyms/suggest", Tag: "gym-request"),
            NotificationType.GymRequests));
}
