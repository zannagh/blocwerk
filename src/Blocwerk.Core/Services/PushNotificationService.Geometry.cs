using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Refresh;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>The wall's 3D, scan and update notices: model and photo-real view ready, runner waits, scans, updates.</summary>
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

    public Task NotifyScanExpiringAsync(Guid wallId, TimeSpan deletesIn) =>
        GuardAsync(nameof(NotifyScanExpiringAsync), async db =>
        {
            var wallName = await WallNameAsync(db, wallId);
            var admins = await WallAdminIdsAsync(db, wallId);
            // Relative, so no time zone or locale of the reader has to be guessed.
            var days = Math.Max(1, (int)Math.Ceiling(deletesIn.TotalDays - 0.01));
            var payload = new PushPayload(
                Title: wallName,
                Body: $"A 3D scan of {wallName} was not processed and is deleted in {days} {(days == 1 ? "day" : "days")}.",
                Url: $"/walls/{wallId}",
                Tag: $"wall-scan-expiring-{wallId}");

            await SendToUsersAsync(admins, payload, type: null);
        });

    public Task NotifyInitialPhotoReadyAsync(Guid wallId) =>
        GuardAsync(nameof(NotifyInitialPhotoReadyAsync), async db =>
        {
            var name = await WallNameAsync(db, wallId);
            await SendToUsersAsync(await WallAdminIdsAsync(db, wallId),
                new PushPayload(name, "Hold detection has finished.", $"/walls/{wallId}", $"wall-ready-{wallId}"),
                NotificationType.WallUpdateReady);
        });

    public Task NotifyServerRunnerStartedAsync(Guid wallId) =>
        GuardAsync(nameof(NotifyServerRunnerStartedAsync), async db =>
        {
            var wallName = await WallNameAsync(db, wallId);
            var payload = new PushPayload(
                Title: wallName,
                Body: $"This server's own runner now works on photos of {wallName}, for example to find holds. You can turn that off in the wall's settings under 3D runners.",
                Url: $"/walls/{wallId}",
                Tag: $"wall-server-runner-{wallId}");

            await SendToUsersAsync(await WallAdminIdsAsync(db, wallId), payload, type: null);
        });

    public Task NotifyWallUpdateReadyAsync(Guid wallId, Guid? startedBy = null) =>
        GuardAsync(nameof(NotifyWallUpdateReadyAsync), async db =>
        {
            var wallName = await WallNameAsync(db, wallId);
            var admins = await WallAdminIdsAsync(db, wallId);

            // Nothing live on the wall yet (see WallFirstSetup): its first setup.
            var firstSetup = await WallFirstSetup.IsFirstSetupAsync(db, wallId);
            var payload = firstSetup
                ? new PushPayload(
                    Title: wallName,
                    Body: $"{wallName} is ready. Check the holds we found, then open the wall to climbers.",
                    Url: $"/walls/{wallId}/update",
                    Tag: $"wall-ready-{wallId}")
                : new PushPayload(
                    Title: wallName,
                    Body: $"The update of {wallName} is ready to review.",
                    Url: $"/walls/{wallId}/update",
                    Tag: $"wall-update-{wallId}");

            await SendToUsersAsync(startedBy is { } by ? [.. admins.Union([by])] : admins, payload, NotificationType.WallUpdateReady);
        });

    public Task NotifyFirstScanLiveAsync(Guid wallId, Guid startedBy) =>
        SendFirstScanAsync(nameof(NotifyFirstScanLiveAsync), wallId, startedBy, async (db, name) =>
        {
            var holds = await (await LiveWallHolds.QueryAsync(db, wallId)).CountAsync();
            return holds == 1
                ? $"{name} is ready: 1 hold found, nobody has checked it yet. Delete it if it is not a hold."
                : $"{name} is ready: {holds} holds found, nobody has checked them yet. Delete what is not a hold.";
        });

    public Task NotifyFirstScanFailedAsync(Guid wallId, Guid startedBy) =>
        SendFirstScanAsync(nameof(NotifyFirstScanFailedAsync), wallId, startedBy, (_, name) =>
            Task.FromResult($"The 3D scan of {name} could not be put on the wall. Open the wall to see why."));

    private Task SendFirstScanAsync(string what, Guid wallId, Guid startedBy, Func<BlocwerkDbContext, string, Task<string>> body) =>
        GuardAsync(what, async db =>
        {
            var name = await WallNameAsync(db, wallId);
            var admins = await WallAdminIdsAsync(db, wallId);
            await SendToUsersAsync(
                [.. admins.Union([startedBy])],
                new PushPayload(name, await body(db, name), $"/walls/{wallId}", $"wall-ready-{wallId}"),
                NotificationType.WallUpdateReady);
        });

    public Task NotifyWallModelProposedAsync(Guid wallId, ScanAskKind ask = default) =>
        GuardAsync(nameof(NotifyWallModelProposedAsync), async db =>
        {
            var wallName = await WallNameAsync(db, wallId);
            var admins = await WallAdminIdsAsync(db, wallId);
            var payload = new PushPayload(
                Title: wallName,
                Body: ask switch
                {
                    ScanAskKind.Choose => $"Some parts of the scan of {wallName} are unclear. Choose in the app what belongs to the wall.",
                    ScanAskKind.Check => $"The scan of {wallName} may not show all of the wall. Check its 3D model in the app, or scan again.",
                    _ => $"The 3D model of {wallName} is ready. Check it and confirm it in the app.",
                },
                Url: $"/walls/{wallId}",
                Tag: $"wall-model-proposed-{wallId}");

            // The model opt-out covers "ready" and "ready to confirm" alike (WallModelReady).
            await SendToUsersAsync(admins, payload, NotificationType.WallModelReady);
        });

    /// <summary>The wall's owner and admins, also those who are through its gym. Internal so it is unit-testable.</summary>
    internal static Task<List<Guid>> WallAdminIdsAsync(Data.BlocwerkDbContext db, Guid wallId) =>
        db.WallMembers.IgnoreQueryFilters()
            .Where(m => m.WallId == wallId && m.Role == WallRole.Admin).Select(m => m.UserId)
            .Union(db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).Select(w => w.OwnerId))
            .Union(db.GymMembers.IgnoreQueryFilters()
                .Where(m => m.Role == GymRole.Admin && db.Walls.Any(w => w.Id == wallId && w.GymId == m.GymId)).Select(m => m.UserId))
            .ToListAsync();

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

    public Task NotifyScanWakeFailedAsync(Guid wallId, Guid userId) =>
        GuardAsync(nameof(NotifyScanWakeFailedAsync), async db =>
        {
            var wallName = await WallNameAsync(db, wallId);
            var body = $"Your scan of {wallName} is waiting: the scan computer did not start. It is tried again later, and the scan goes on once it is online.";
            var payload = new PushPayload(Title: wallName, Body: body, Url: $"/walls/{wallId}", Tag: $"wall-scan-wait-{wallId}");
            await SendToUsersAsync([userId], payload, NotificationType.WallModelReady);
        });
}
