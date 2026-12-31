using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services;

/// <summary>
/// Saves/removes browser push subscriptions and sends notifications for domain events, to browsers (Web Push) and to
/// the companion app (APNs). Recipient resolution runs inline (a fast DB query); the actual sends are drained on
/// background queues. Every notify method takes the acting user so the actor is never notified about
/// their own action, and honours each recipient's opt-out mask. A channel whose keys are not configured
/// sends nothing; with neither configured the whole feature is a safe no-op.
/// </summary>
public interface IPushNotificationService
{
    /// <summary>The VAPID public key handed to the client as the applicationServerKey, or null when unconfigured.</summary>
    string? PublicKey { get; }

    /// <summary>Upserts a subscription by its endpoint, refreshing keys/user-agent and LastSeenUtc.</summary>
    Task SaveSubscriptionAsync(Guid userId, string endpoint, string p256dh, string auth, string? userAgent);

    /// <summary>Removes the subscription with the given endpoint, if any.</summary>
    Task RemoveSubscriptionAsync(string endpoint);

    /// <summary>Notifies the wall's members (except the actor) that a session started.</summary>
    Task NotifySessionStartedAsync(Guid wallId, Guid actorId);

    /// <summary>Notifies the wall's members (except the actor) that a boulder was published.</summary>
    Task NotifyBoulderAddedAsync(Guid wallId, Guid boulderId, Guid actorId);

    /// <summary>Notifies the boulder's setters + creator (except the actor) of a new comment.</summary>
    Task NotifyCommentAsync(Guid boulderId, Guid actorId);

    /// <summary>
    /// Notifies the boulder's setters + creator (except the actor) of a person's first send/flash. The same person and
    /// boulder again within a day is not announced, so deleting and logging it again says nothing.
    /// <paramref name="laps"/>: the laps of a circuit, when stated.
    /// </summary>
    Task NotifyAscentAsync(Guid boulderId, Guid actorId, bool isFlash, int? laps = null);

    /// <summary>Notifies whoever decides on the boulder's grade that somebody proposes another one.</summary>
    Task NotifyGradeProposalAsync(Guid boulderId, Guid actorId, string? grade, int lap = 1);

    /// <summary>Notifies those in a grade discussion (the ones who decide, and the ones who voted) except the author of a new message.</summary>
    Task NotifyGradeDiscussionAsync(Guid boulderId, Guid actorId, int lap = 1) => Task.CompletedTask;

    /// <summary>
    /// Notifies the boulder's setters + creator (except the actor) of a new beta video. Called at the upload and again when the
    /// clip is converted for the first time: a wall sends at the first, a gym's section, which shows no clip before, at the second.
    /// </summary>
    Task NotifyBetaAsync(Guid boulderId, Guid actorId, bool converted = false);

    /// <summary>
    /// Tells the wall's admins and owner that people asked to join: "N people asked to join", with no name and no text, under
    /// one tag per wall so a newer notice replaces the older. The caller sends at most one per wall an hour. Opt-out
    /// <see cref="NotificationType.AccessRequested"/>.
    /// </summary>
    Task NotifyAccessRequestedAsync(Guid wallId, string wallName, int waiting, IReadOnlyCollection<Guid> wallAdminIds) => Task.CompletedTask;

    /// <summary>Tells the app admins that somebody asked for a gym, without a name. Opt-out <see cref="NotificationType.GymRequests"/>.</summary>
    Task NotifyGymRequestedAsync(IReadOnlyCollection<Guid> appAdminIds) => Task.CompletedTask;

    /// <summary>
    /// Tells the person who asked for a gym about the answer: <paramref name="gymId"/> is the new gym, or null when it was
    /// declined. Opt-out <see cref="NotificationType.GymRequests"/>.
    /// </summary>
    Task NotifyGymRequestAnsweredAsync(Guid userId, Guid? gymId) => Task.CompletedTask;

    /// <summary>Tells the app admins that somebody added a gym, without a name. Opt-out <see cref="NotificationType.GymRequests"/>.</summary>
    Task NotifyGymAddedAsync(IReadOnlyCollection<Guid> appAdminIds, Guid gymId) => Task.CompletedTask;

    /// <summary>Tells the app admins that somebody asked for another home wall. Opt-out <see cref="NotificationType.GymRequests"/>.</summary>
    Task NotifyWallRequestedAsync(IReadOnlyCollection<Guid> appAdminIds) => Task.CompletedTask;

    /// <summary>Tells a person the answer to their request for another home wall. Opt-out <see cref="NotificationType.GymRequests"/>.</summary>
    Task NotifyWallRequestAnsweredAsync(Guid userId, bool approved) => Task.CompletedTask;

    /// <summary>Tells the app admins that somebody claimed a gym. Opt-out <see cref="NotificationType.GymRequests"/>.</summary>
    Task NotifyGymClaimedAsync(IReadOnlyCollection<Guid> appAdminIds) => Task.CompletedTask;

    /// <summary>Tells the person who claimed a gym about the answer: <paramref name="gymId"/> is the gym when approved, null when declined. Opt-out <see cref="NotificationType.GymRequests"/>.</summary>
    Task NotifyGymClaimAnsweredAsync(Guid userId, Guid? gymId) => Task.CompletedTask;

    /// <summary>Tells a person that an app admin made them the maintainer of a gym. Opt-out <see cref="NotificationType.GymRequests"/>.</summary>
    Task NotifyGymHandedOverAsync(Guid userId, Guid gymId) => Task.CompletedTask;

    /// <summary>
    /// Tells people that they lost their role in a gym because it was handed over, and where to write. It does not say to
    /// whom it went. Opt-out <see cref="NotificationType.GymRequests"/>.
    /// </summary>
    Task NotifyGymRoleEndedAsync(Guid gymId, IReadOnlyCollection<Guid> userIds) => Task.CompletedTask;

    /// <summary>Tells admins of a gym that a hand-over made them moderators; they stay in the gym. Opt-out <see cref="NotificationType.GymRequests"/>.</summary>
    Task NotifyGymDemotedAsync(Guid gymId, IReadOnlyCollection<Guid> userIds) => Task.CompletedTask;

    /// <summary>Notifies the wall's members (except the actor) that someone joined.</summary>
    Task NotifyMemberJoinedAsync(Guid wallId, Guid actorId);

    /// <summary>
    /// Tells the admin who started an in-app capture that its 3D wall model is ready. Unlike the other
    /// notices this goes TO the actor — they asked for the long-running job and are waiting for it.
    /// </summary>
    Task NotifyWallModelReadyAsync(Guid wallId, Guid userId);

    /// <summary>
    /// Tells the same admin that the capture's photo-real (Gaussian splat) view is ready, too. Shares
    /// the <see cref="Enums.NotificationType.WallModelReady"/> opt-out: it is the second half of the
    /// same "my 3D capture is done" story, not a new kind of notice.
    /// </summary>
    Task NotifyWallPhotoRealReadyAsync(Guid wallId, Guid userId);

    /// <summary>
    /// Tells the same admin that the capture's 3D work has waited a day for a 3D runner and none was online: it will be done
    /// once one becomes available. Same opt-out as the model notice: it is part of the same capture story.
    /// </summary>
    Task NotifyNoRunnerAsync(Guid wallId, Guid userId);

    /// <summary>
    /// Warns the wall's owner and admins that a scan nobody processed is deleted in <paramref name="deletesIn"/>. Sent
    /// whatever notices they opted out of: it is about their data being deleted.
    /// </summary>
    Task NotifyScanExpiringAsync(Guid wallId, TimeSpan deletesIn) => Task.CompletedTask;

    /// <summary>
    /// Tells the wall's owner and admins that a wall update (new panel photos, or a processed scan) is ready to review.
    /// Nobody is left out as the actor: a background job finished it. Opt-out <see cref="NotificationType.WallUpdateReady"/>.
    /// </summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="startedBy">Told as well when not among them: who started it, a site admin for example.</param>
    /// <returns>A task.</returns>
    Task NotifyWallUpdateReadyAsync(Guid wallId, Guid? startedBy = null) => Task.CompletedTask;

    /// <summary>
    /// Tells the same people that a new wall's first scan is live, and how many holds it found that nobody has checked yet.
    /// Opt-out <see cref="NotificationType.WallUpdateReady"/>.
    /// </summary>
    Task NotifyFirstScanLiveAsync(Guid wallId, Guid startedBy) => Task.CompletedTask;

    /// <summary>Tells the same people that a new wall's first scan could not be put on the wall; the wall's page says why.</summary>
    Task NotifyFirstScanFailedAsync(Guid wallId, Guid startedBy) => Task.CompletedTask;

    Task NotifyInitialPhotoReadyAsync(Guid wallId) => Task.CompletedTask;

    /// <summary>
    /// Tells the wall's owner and admins that the server's own runner has started to work on the wall's photos, and where to
    /// turn it off. The caller sends it once per wall. Sent whatever notices they opted out of: it is about where the photos go.
    /// </summary>
    Task NotifyServerRunnerStartedAsync(Guid wallId) => Task.CompletedTask;

    /// <summary>
    /// Tells the wall's owner and admins that the 3D model a first scan made is ready for a person to check and confirm.
    /// Opt-out <see cref="NotificationType.WallModelReady"/>.
    /// </summary>
    Task NotifyWallModelProposedAsync(Guid wallId, Capture.Scan.Processing.ScanAskKind ask = default) => Task.CompletedTask;

    /// <summary>
    /// Tells a scan's uploader that its processing still waits after <paramref name="minutes"/> minutes, and why: a runner
    /// that may process it is online but has not taken it, or none is online.
    /// </summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="userId">The scan's uploader.</param>
    /// <param name="runnerOnline">Whether a runner that may process it is online.</param>
    /// <param name="minutes">How long it has waited.</param>
    /// <returns>A task.</returns>
    Task NotifyScanWaitingAsync(Guid wallId, Guid userId, bool runnerOnline, int minutes);

    /// <summary>Tells a scan's uploader that the scan computer was switched on for it but did not start; it is tried again later.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="userId">The scan's uploader.</param>
    /// <returns>A task.</returns>
    Task NotifyScanWakeFailedAsync(Guid wallId, Guid userId) => Task.CompletedTask;

    /// <summary>
    /// Tells the wall's admins (<paramref name="wallAdminIds"/>) and the app admins (<paramref name="appAdminIds"/>) that
    /// something was reported; the caller has left out the reporter and the person reported. Opt-out
    /// <see cref="NotificationType.ContentReported"/>.
    /// </summary>
    Task NotifyContentReportedAsync(Guid wallId, IReadOnlyCollection<Guid> wallAdminIds, IReadOnlyCollection<Guid> appAdminIds) =>
        Task.CompletedTask;

    /// <summary>Tells the app admins that a gym was reported; the same opt-out as <see cref="NotifyContentReportedAsync"/>.</summary>
    Task NotifyGymReportedAsync(IReadOnlyCollection<Guid> appAdminIds) => Task.CompletedTask;

    /// <summary>
    /// Tells a gym's team that one climber marked many boulders there as gone, without saying who; leads to
    /// <paramref name="boulderId"/>, the last of them, where the team can bring them back. The same opt-out as
    /// <see cref="NotifyContentReportedAsync"/>.
    /// </summary>
    Task NotifyManyArchivedAsync(Guid gymId, Guid boulderId, int boulders, IReadOnlyCollection<Guid> teamIds) => Task.CompletedTask;

    /// <summary>Tells a gym's admins that its plan resets a section tomorrow. Opt-out <see cref="NotificationType.SettingPlan"/>.</summary>
    Task NotifyResetTomorrowAsync(Guid gymId, Guid sectionId, string section, int boulders, IReadOnlyCollection<Guid> adminIds) => Task.CompletedTask;

    /// <summary>
    /// Broadcasts an "app back online" notice to every subscribed user who has not opted out of
    /// <see cref="NotificationType.AppOnline"/>. For use ONLY after a real downtime window.
    /// </summary>
    Task NotifyAppOnlineAsync();

    /// <summary>
    /// Notifies site administrators only (subscribed, not opted out of
    /// <see cref="NotificationType.AppOnline"/>) that a new version was deployed. Gated under the same
    /// AppOnline flag as <see cref="NotifyAppOnlineAsync"/>; sent on every deploy, including routine ones.
    /// </summary>
    Task NotifyDeploymentAsync();
}
