using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services;

/// <summary>The "your 3D wall model / photo-real view is ready" notices of the in-app glyph capture.</summary>
public sealed partial class PushNotificationService
{
    public Task NotifyWallModelReadyAsync(Guid wallId, Guid userId) =>
        GuardAsync(nameof(NotifyWallModelReadyAsync), async db =>
        {
            var wallName = await WallNameAsync(db, wallId);
            var payload = new PushPayload(
                Title: wallName,
                Body: $"3D model ready for {wallName}.",
                Url: $"/walls/{wallId}",
                Tag: $"wall-model-{wallId}");

            // Opt-outs are honoured inside the fan-out (WallModelReady bit).
            await SendToUsersAsync([userId], payload, NotificationType.WallModelReady);
        });

    public Task NotifyWallPhotoRealReadyAsync(Guid wallId, Guid userId) =>
        GuardAsync(nameof(NotifyWallPhotoRealReadyAsync), async db =>
        {
            var wallName = await WallNameAsync(db, wallId);
            var payload = new PushPayload(
                Title: wallName,
                Body: $"Photo-real view ready for {wallName}.",
                Url: $"/walls/{wallId}/3d",
                Tag: $"wall-photoreal-{wallId}");

            // Same opt-out bit as the model notice (WallModelReady).
            await SendToUsersAsync([userId], payload, NotificationType.WallModelReady);
        });

    public Task NotifyNoRunnerAsync(Guid wallId, Guid userId) =>
        GuardAsync(nameof(NotifyNoRunnerAsync), async db =>
        {
            var wallName = await WallNameAsync(db, wallId);
            var payload = new PushPayload(
                Title: wallName,
                Body: $"No 3D runner was online for a day. The 3D work for {wallName} will be done once one becomes available.",
                Url: $"/walls/{wallId}",
                Tag: $"wall-runner-wait-{wallId}");

            // Same opt-out bit as the model notice (WallModelReady).
            await SendToUsersAsync([userId], payload, NotificationType.WallModelReady);
        });

    public Task NotifyScanWaitingAsync(Guid wallId, Guid userId, bool runnerOnline, int minutes) =>
        GuardAsync(nameof(NotifyScanWaitingAsync), async db =>
        {
            var wallName = await WallNameAsync(db, wallId);
            var body = runnerOnline
                ? $"Your scan of {wallName} is waiting: a 3D runner is online but hasn't taken it for {minutes} minutes."
                : $"Your scan of {wallName} is waiting: no 3D runner that processes scans has been online for {minutes} minutes. It goes on once one is.";
            var payload = new PushPayload(Title: wallName, Body: body, Url: $"/walls/{wallId}", Tag: $"wall-scan-wait-{wallId}");

            // Same opt-out bit as the model notice (WallModelReady).
            await SendToUsersAsync([userId], payload, NotificationType.WallModelReady);
        });
}
