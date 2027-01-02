// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The reviewed classification of every <c>ExecuteUpdate</c>/<c>ExecuteDelete</c> on a feed-covered entity (design §5.3,
/// B2; PR 1.3), checked by <see cref="FeedBulkSiteGuardTests"/>. A site that changes what a viewer sees appends its rows in
/// the write's transaction (<see cref="FeedBulkHandling.Rows"/> or <see cref="FeedBulkHandling.Resync"/>, through
/// <c>FeedBulkWrite</c>, <c>FeedVideoBulk</c> or <c>FeedAccountRows</c>); every other site says why nobody sees it.
/// </summary>
internal static class FeedBulkSites
{
    private const string Core = "Blocwerk.Core/";
    private const string Erase = Core + "Services/AccountDeletionService.Erase.cs";
    private const string TrainingConsent = "the owner's agreement to training photos, read only by the owner's own settings (FeedCoverage: excluded)";
    private const string Merge = Core + "Services/AccountMergeService.cs";
    private const string MergeRest = Core + "Services/AccountMergeService.Remaining.cs";
    private const string ErasedWalls = "the erasure's walls each get a wall.resync in its transaction (FeedAccountRows.EraseAsync)";
    private const string MergedWalls = "the source's walls each get a wall.resync in the merge's transaction (FeedAccountRows.MergeAsync)";
    private const string Quarantined = "Assets/Resolution/AssetHashQuarantine.cs";
    private const string QuarantineReason = "a mismatched hash cleared WHERE hash = the failed sha: wall.manifest in the clear's transaction";
    private const string GpuQueue = "GPU job queue bookkeeping (claim, lease, preview, result); progress goes through IWallPulse and results land on mapped rows";

    private const string RecognitionQueue = "recognition job queue bookkeeping (claim, lease, end); the waiting caller writes the mapped rows";

    /// <summary>
    /// Gets the entities that are not wall-scoped but whose bulk writes still reach the feed as rows for one user (an
    /// external ascent: <c>ticks.resync</c>), so the guard scans them too.
    /// </summary>
    public static IReadOnlySet<Type> UserScoped { get; } = new HashSet<Type> { typeof(ExternalAscent) };

    /// <summary>Gets the calls a handled site's class must make (in the file or a sibling partial).</summary>
    public static IReadOnlyList<string> Markers { get; } = ["FeedBulkWrite.", "FeedVideoBulk.", "FeedAccountRows."];

    /// <summary>Gets every classified site.</summary>
    public static IReadOnlyList<FeedBulkSite> All { get; } =
    [
        .. Handled(),
        .. Account(),
        .. Health(),
        .. Workflow(),
        .. Gpu(),
        .. Demo(),
        .. GymRemovalFeedSites.All(),
    ];

    private static IEnumerable<FeedBulkSite> Handled() =>
    [
        Rows("Services/BetaVideoService.cs", typeof(BetaVideo), 1, "admin re-encode queue: video.status per queued clip (FeedVideoBulk.StatusAsync)"),
        Rows("Grades/GradeDisputeThreads.cs", typeof(GradeDiscussion), 1, "a lapsed dispute closes its discussion: discussion.changed"),
        Rows("Grades/GradeDisputeRemoval.cs", typeof(GradeDiscussionMessage), 1, "a moderator removes a reported message: discussion.changed"),
        Rows("Feed/FeedVideoBulk.cs", typeof(BetaVideo), 1, "the uploader's delete: video.deleted per clip, the clips locked and the delete narrowed to them"),
        Rows("Services/BetaVideoNormalizer.cs", typeof(BetaVideo), 3, "Processing, Ready (file + poster in one write) and Failed: video.status"),
        Rows("Services/BetaVideoCleaner.cs", typeof(BetaVideo), 2, "the file swapped for its clean copy, and one that cannot be cleaned taken from the members: video.status"),
        Rows("Services/BetaVideoNormalizationService.cs", typeof(BetaVideo), 1, "startup reset of stale Processing clips to Pending: video.status"),
        Rows("Services/WallPhotoPrivacyService.Slots.cs", typeof(WallImage), 2, "gallery rewrite and size/hash repair: gallery.changed in the rewrite's transaction"),
        Rows("Services/WallPhotoPrivacyService.Slots.cs", null, 1, "photo columns (wall, panel, reset; live and staged): wall.manifest per rewrite, Setters for staged"),
        Rows("EarlierPhotos/WallPhotoEraser.cs", typeof(WallPanel), 1, "an earlier photo removed for good: wall.manifest and wall.updated in the removal's transaction"),
        Rows("EarlierPhotos/WallPhotoEraser.cs", typeof(WallReset), 1, "an earlier photo removed for good: wall.manifest and wall.updated in the removal's transaction"),
        Rows("EarlierPhotos/WallPhotoEraser.cs", typeof(Wall), 1, "an earlier photo removed for good: wall.manifest and wall.updated in the removal's transaction"),
        Rows("Capture/Retention/SupersededModelRetention.cs", typeof(WallGeometryModel), 1, "retired models stripped: view3d.changed in the strip's transaction"),
        Rows("LookOver/WallLookOverService.Missing.cs", typeof(Hold), 1, "Hold.NeedsReview after a tap-move: hold.changed, in one transaction with the settle"),
        Rows("Services/HoldProducts/HoldProductFeed.cs", typeof(Hold), 2, "a merge repoints the holds of a product: wall.resync for every wall showing either product, in the merge's transaction"),
        Rows("Access/VisitorHomes.cs", typeof(User), 1, "a wall that is no longer public stops being a visitor's home: user.profile to their own devices, in the write's transaction"),
        Rows("Access/HiddenGymHomes.cs", typeof(User), 1, "a hidden gym stops being the home of those with no role in it: user.profile to their own devices, in the write's transaction"),
        Excluded("Services/HoldTexturePlacementService.EditedWrite.cs", typeof(Hold), 1, "a no-op row lock (FacetId = FacetId) that guards the edited write"),
        Excluded("Data/LinkedHoldSyncStartup.cs", typeof(Wall), 1, "Wall.LinkedHoldSyncVersion only (an unseen column); the hold writes before it are SaveChanges and mapped"),
        Excluded(
            "Data/AttemptActivityBackfill.cs", typeof(ActivityLogEntry), 2,
            "startup cleanup of old attempt entries: AttemptId (an unseen column), and orphans of deleted attempts, which lists drop on their next load"),
        Excluded("Feed/WallChangeRetention.cs", null, 1, "the feed's own retention of WallChange rows"),
        Excluded(
            "Services/HoldProducts/Shapes/HoldModelUpkeep.cs", typeof(HoldProductModel), 1,
            "an empty FrameId filled with the file's hash's, which readers took it for already: nothing they see changes"),
        Resync("Services/TopLogger/TopLoggerImportService.cs", typeof(ExternalAscent), 1, "grade mapping: ticks.resync to the user"),
        Resync("Services/StoredTopLoggerService.cs", typeof(ExternalAscent), 1, "the imported climbs deleted: ticks.resync to the user"),
        .. Quarantine(),
    ];

    private static IEnumerable<FeedBulkSite> Quarantine() =>
    [
        Rows(Quarantined, typeof(WallPanel), 1, QuarantineReason),
        Rows(Quarantined, typeof(Wall), 1, QuarantineReason),
        Rows(Quarantined, typeof(WallReset), 1, QuarantineReason),
        Rows(Quarantined, typeof(BetaVideo), 1, QuarantineReason),
        Rows(Quarantined, typeof(WallImage), 1, QuarantineReason),
        Rows(Quarantined, typeof(WallGeometryTexture), 2, QuarantineReason + " (texture and mask)"),
        Rows(Quarantined, typeof(WallGeometrySplat), 3, QuarantineReason + " (full scene, mobile copy, ladder level)"),
    ];

    private static IEnumerable<FeedBulkSite> Account() =>
    [
        Resync(Erase, typeof(ActivityLogEntry), 1, "user-typed log details blanked; " + ErasedWalls),
        Resync(Erase, typeof(Attempt), 1, "tick notes blanked; " + ErasedWalls),
        Resync(Core + "Services/BetaVideoDeletion.cs", typeof(BetaVideo), 1, "the erased person's clips deleted; " + ErasedWalls),
        Resync(Erase, typeof(WallMember), 1, "memberships deleted; " + ErasedWalls + "; their devices reload and lose the wall"),
        Resync(Erase, typeof(ExternalAscent), 1, "imported ascents deleted; the erasure scrubs every row addressed to the user"),
        Resync(Erase, typeof(BoulderFavorite), 1, "user-private (favorite.changed is User); the erasure scrubs every row addressed to the user"),
        Resync(Erase, typeof(GradeVote), 1, "the erased person's votes; " + ErasedWalls),
        Resync(Erase, typeof(BoulderProject), 1, "user-private (project.changed is User); the erasure scrubs every row addressed to the user"),
        Excluded(Merge, typeof(GradeDiscussionMessage), 1, "the merged person's messages move to the kept account; the merge resyncs those walls"),
        Excluded(Erase, typeof(BoulderStyleVote), 1, "the erased person's votes on gym boulders (FeedCoverage: excluded)"),
        Excluded(Erase, typeof(Activity), 1, "user-private training activity (FeedCoverage: excluded)"),
        Excluded(Erase, typeof(ClimbingSession), 1, "user-private check-ins (FeedCoverage: excluded)"),
        Excluded(Core + "Services/AccountDeletionService.Training.cs", typeof(WallTrainingConsent), 1, TrainingConsent),
        Excluded(Erase, typeof(WallFormerGuest), 1, "who left a wall as a guest; no wall view shows it (FeedCoverage: excluded)"),
        Excluded(
            Core + "Services/ContentReportService.Queue.cs",
            typeof(WallAccessRequest),
            1,
            "an admin removing a reported request declines it (FeedCoverage: excluded)"),
        Excluded(Erase, typeof(WallAccessRequest), 1, "the erased person's requests to join a public wall; no wall view shows them (FeedCoverage: excluded)"),
        Excluded(
            Core + "Public/AccessRequests/WallAccessRequestService.Admin.cs",
            typeof(WallAccessRequest),
            1,
            "an admin's single-use decision on a request (FeedCoverage: excluded); the membership it may add is a tracked WallMember save"),
        Excluded(
            Core + "Public/AccessRequests/WallAccessRequestService.Blocked.cs",
            typeof(WallAccessRequest),
            1,
            "an admin takes a block on a requester back (FeedCoverage: excluded)"),
        Excluded(
            Core + "Public/AccessRequests/WallAccessRequestService.Notice.cs",
            typeof(WallAccessRequest),
            1,
            "claims the hour's admin notice on the request row (FeedCoverage: excluded)"),
        Excluded(Erase, typeof(ApiKey), 2, "credentials: wall keys handed to the owner, user keys deleted; no wall view shows them"),
        Excluded(
            Core + "Services/ContentReportErasure.cs",
            typeof(ContentReport),
            2,
            "the erased person's report notes and snapshots blanked; reports reach admins' queues, never the feed (FeedCoverage: excluded)"),
        Resync(Core + "Services/AccountDeletionService.Ownership.cs", typeof(Wall), 2, "ownership transfer and maintenance release; " + ErasedWalls),
        Rows(
            Core + "Access/PublicWalls.cs",
            typeof(Wall),
            4,
            "the owner's public flag and the way out of a gym: wall.updated in the change's transaction, so a visitor's stream decides again; whether visitors see the leaderboard: no row, an open page notices by its stamp; and the flag cleared "
            + "as a wall changes hands in the erasure's ownership transfer: " + ErasedWalls),
        Excluded(Core + "Gyms/GymAccountChanges.cs", typeof(SectionResetPlan), 2, "who set a date is cleared or moved with the account (FeedCoverage: excluded)"),
        Excluded(Core + "Gyms/Plan/SectionArchiving.cs", typeof(SectionResetPlan), 1, "a section's date taken off with a reset by hand or its undo (FeedCoverage: excluded)"),
        Excluded(Core + "Gyms/Plan/SettingPlanService.cs", typeof(SectionResetPlan), 1, "dates taken off by the gym's team (FeedCoverage: excluded)"),
        Excluded(Core + "Gyms/Plan/SettingPlanRunner.Notice.cs", typeof(SectionResetPlan), 1, "the mark that the admins were told (FeedCoverage: excluded)"),
        Excluded(Core + "Gyms/GymSectionOwner.cs", typeof(Wall), 1, "the owner of a gym's sections, which no wall view shows and no feed serves"),
        Resync(Merge, typeof(Attempt), 1, MergedWalls),
        Resync(Merge, typeof(ActivityLogEntry), 2, MergedWalls),
        Resync(Merge, typeof(BoulderComment), 1, MergedWalls),
        Resync(Merge, typeof(Boulder), 1, MergedWalls),
        Resync(Merge, typeof(GradeProposal), 1, MergedWalls),
        Resync(Merge, typeof(BetaVideo), 1, MergedWalls),
        Resync(Merge, typeof(HoldLink), 1, MergedWalls),
        Resync(Merge, typeof(Wall), 2, "owner and staging stamp; " + MergedWalls),
        Resync(Merge, typeof(WallPanel), 1, "staging stamp; " + MergedWalls),
        Resync(Merge, typeof(WallReset), 1, MergedWalls),
        Excluded(Core + "Services/AccountMergeService.Training.cs", typeof(WallTrainingConsent), 1, TrainingConsent),
        Excluded(Merge, typeof(WallRemovedPhoto), 1, "who removed a photo; only the admins' list names them, read on demand (FeedCoverage: excluded)"),
        Resync(Core + "Services/AccountMergeService.Imports.cs", typeof(ExternalAscent), 1, "imported climbs moved; the target's devices get user.resync (FeedAccountRows.MergeAsync)"),
        Resync(Core + "Services/AccountMergeService.Hidden.cs", typeof(User), 2, "what others see of the joined account; the target's devices get user.resync (FeedAccountRows.MergeAsync)"),
        Resync(MergeRest, typeof(Wall), 1, "update mode follows its holder; " + MergedWalls),
        Excluded(MergeRest, typeof(WallHoldProduct), 1, "who last changed a wall's own product data, never shown"),
        Excluded(MergeRest, typeof(HoldProductModel), 1, "who last sent a 3D shape, never shown"),
        Excluded(MergeRest, typeof(ContentReport), 5, "moderation queue, read on demand (FeedCoverage: excluded)"),
        Excluded(MergeRest, typeof(GpuRunnerApproval), 1, "whose approval it is, runner administration"),
        Excluded(MergeRest, typeof(WallRefresh), 1, "whose run it is (update procedure)"),
        Excluded(MergeRest, typeof(WallUpdateSession), 2, "whose update it is (update procedure)"),
        Excluded(MergeRest, typeof(WallCapture), 1, "whose capture it is (unpublished capture workflow)"),
        Excluded(Merge, typeof(User), 2, "a no-op row lock on User.HealthSyncSince, taken in Health writes' order, and User.SessionsEndedAt: the owner's own sessions, not among UserProfileFeedMapper's columns"),
        Excluded(Merge, typeof(Activity), 1, "user-private training activity (FeedCoverage: excluded)"),
        Excluded(Merge, typeof(ClimbingSession), 2, "user-private check-ins, and a second past session open for logging closed (FeedCoverage: excluded)"),
        Excluded(Merge, typeof(ApiKey), 1, "credentials; no wall view shows them"),
        Resync(Erase, typeof(AppleLink), 1, "the linked Apple ID deleted; the erasure scrubs every row addressed to the user"),
        Resync(Merge, typeof(AppleLink), 2, "the source's Apple ID moved or dropped; the target's devices get user.resync (FeedAccountRows.MergeAsync)"),
        Excluded("Services/ApiKeyService.Validation.cs", typeof(ApiKey), 1, "LastUsedAt stamp on validation"),
        Excluded("Blocwerk.Authentication/Services/CurrentUserService.cs", typeof(User), 1, "User.TotpSecretProtected of a set-up not switched on yet: the second factor, not among UserProfileFeedMapper's columns and not a feed event"),
        Excluded("Blocwerk.Authentication/Services/CurrentUserService.SecondFactor.cs", typeof(User), 1, "two-factor on (TotpEnabled, TotpLastUsedStep): shown on the profile and the app's security card, which read it when they open"),
        Excluded("Blocwerk.Authentication/Services/RecoveryCodeSignIn.cs", typeof(User), 1, "User.FailedAuthCount and LockoutUntil at a sign-in: shown nowhere (UserProfileFeedMapper: logins and lockouts map to nothing)"),
        Excluded("SecondFactor/SecondFactorRows.cs", typeof(User), 2, "two-factor off, read by whoever shows it when it opens; and SecondFactorEvent with its time, the web's notice for the owner's next visit, which no app shows"),

        // The query of these three is AuthenticatorCodeUse.Unused, in another file: always the owner's row in Users.
        Excluded("Blocwerk.Authentication/Services/CurrentUserService.SecondFactor.cs", null, 1, "User.TotpLastUsedStep only: no page, route or app shows it, and the server reads it for every code"),
        Excluded("Blocwerk.Authentication/Services/AccountReauthService.cs", null, 1, "User.TotpLastUsedStep only: no page, route or app shows it, and the server reads it for every code"),
        Excluded("Blocwerk.Authentication/Services/PasswordCredentialCheck.cs", null, 1, "User.TotpLastUsedStep, FailedAuthCount and LockoutUntil at a sign-in: shown nowhere (UserProfileFeedMapper: logins and lockouts map to nothing)"),
        Excluded("Services/LoginLockoutService.cs", typeof(User), 3, "User.FailedAuthCount and LockoutUntil only: the count of sign-in tries, not among UserProfileFeedMapper's columns and not a feed event"),
        Excluded("Services/SignOutEverywhereService.cs", typeof(User), 1, "User.SessionsEndedAt only: when the owner ended their browser sessions, not among UserProfileFeedMapper's columns and not a feed event"),
        Excluded("Services/TermsService.cs", typeof(User), 1, "User.TermsAcceptedAt only: the owner's agreement to the community rules, not among UserProfileFeedMapper's columns and not a feed event"),
        Excluded("Public/PublicWallNoticeService.cs", typeof(User), 2, "the two moments of the notice about public walls: the person's own, not among UserProfileFeedMapper's columns and not a feed event"),
    ];

    // Health times and ratings are read by their owner only (the wall leaderboard leaves Health times out), and no feed row carries them.
    private static IEnumerable<FeedBulkSite> Health() =>
    [
        Excluded("Services/Health/HealthDataRemoval.cs", typeof(Activity), 2, "Health times, the Health rating and Revision of a user-private activity (FeedCoverage: excluded)"),
        Excluded("Services/Health/HealthTimeService.Write.cs", typeof(Activity), 2, "Health times, the Health rating and Revision of a user-private activity (FeedCoverage: excluded)"),
        Excluded("WallTraining/TrainingAccessService.cs", typeof(User), 1, "a no-op row lock on User.HealthSyncSince, as the account merge takes it: nothing changes"),
        Excluded("Services/Health/HealthTimeService.cs", typeof(User), 4, "User.HealthSyncSince and HealthRatingsCountSince only (opt-in, opt-out, the yes to its ratings and a no-op row lock): the owner's own setting, not among UserProfileFeedMapper's columns"),
    ];

    private static IEnumerable<FeedBulkSite> Workflow() =>
    [
        Excluded("Capture/FollowUp/CaptureFollowUpRecordStore.cs", typeof(WallCapture), 1, "capture follow-up record (unpublished capture workflow)"),

        // The query is the caller's, so the scanner cannot read the entity: always TrainingBundle, which no feed covers.
        Excluded("WallTraining/Bundles/TrainingReviewService.Decide.cs", null, 1, "an administrator's decision on a training photo's version; no wall view shows it"),
        Excluded("Capture/WallCaptureProcessor.cs", typeof(WallCapture), 1, "capture retry counter (unpublished capture workflow)"),
        Excluded("Data/CaptureTimelineMerge.cs", typeof(WallCapture), 2, "capture timeline (unpublished capture workflow)"),
        Excluded("Runners/GpuJobQueue.Scan.cs", typeof(WallCapture), 3, "scan processing state following its job, when it ends, or when its import was interrupted (unpublished capture workflow)"),
        Excluded("HoldLinks/HoldLinkSuggestionService.cs", typeof(HoldLinkSuggestion), 1, "pending link suggestions, an editor workflow; accepting one saves HoldLink rows"),
        Excluded("LookOver/WallLookOverService.Answers.cs", typeof(WallLookOverFinding), 3, "look-over answer claims (update-procedure workflow)"),
        Excluded("LookOver/WallLookOverService.Missing.cs", typeof(WallLookOverFinding), 2, "look-over claim and release (update-procedure workflow)"),
        Excluded("LookOver/WallLookOverService.Settle.cs", typeof(WallLookOverFinding), 1, "look-over settle claim (update-procedure workflow)"),
        Excluded("Refresh/Review/UpdateReviewService.Answers.cs", typeof(WallRefresh), 1, "refresh summary request stamp (update procedure)"),
        Excluded("Refresh/WallRefreshProcessor.Resummarize.cs", typeof(WallRefresh), 1, "refresh summary request cleared (update procedure)"),
        Excluded("Refresh/Review/UpdateReviewService.HoldAnswers.cs", typeof(WallUpdateSession), 1, "update-session activity stamp"),
        Excluded("Services/WallService.Create.cs", typeof(WallPanel), 1, "clears the pending-detection marker, never shown in the feed; the holds written in the same transaction carry their own rows"),
        Excluded("Services/WallPanelService.SessionStagedEdit.cs", typeof(WallUpdateSession), 1, "update-session activity stamp on a staged edit"),
        Excluded("Services/WallUpdateSessionService.Defaults.cs", typeof(WallUpdateSession), 1, "update-session row lock (UpdatedAt = UpdatedAt)"),
        Excluded("Services/WallUpdateSessionService.Relocations.cs", typeof(WallUpdateSession), 1, "update-session activity stamp"),
    ];

    private static IEnumerable<FeedBulkSite> Gpu() =>
    [
        Excluded("Runners/GpuJobQueue.cs", typeof(GpuJob), 1, GpuQueue),
        Excluded("Runners/GpuJobQueue.Claim.cs", typeof(GpuJob), 1, GpuQueue),
        Excluded("Runners/GpuJobQueue.Compute.cs", typeof(GpuJob), 2, GpuQueue),
        Excluded("Runners/GpuJobQueue.Holds.cs", typeof(GpuJob), 2, GpuQueue),
        Excluded("Runners/GpuJobQueue.LeftoverRetention.cs", typeof(GpuJob), 1, GpuQueue),
        Excluded("Runners/GpuJobQueue.Scan.cs", typeof(GpuJob), 1, GpuQueue),
        Excluded("Capture/Scan/Processing/ScanResultImporter.Failure.cs", typeof(GpuJob), 1, GpuQueue),
        Excluded("EarlierPhotos/ScanOriginals.cs", typeof(GpuJob), 1, GpuQueue),
        Excluded("Runners/GpuJobQueue.Preview.cs", typeof(GpuJob), 2, GpuQueue),
        Excluded("Runners/GpuJobQueue.PreviewInstall.cs", typeof(GpuJob), 3, GpuQueue),
        Excluded("Runners/GpuJobQueue.Reattach.cs", typeof(GpuJob), 1, GpuQueue),
        Excluded("Runners/GpuJobQueue.Release.cs", typeof(GpuJob), 1, GpuQueue),
        Excluded("Runners/GpuJobQueue.Report.cs", typeof(GpuJob), 1, GpuQueue),
        Excluded("Runners/GpuJobQueue.Result.cs", typeof(GpuJob), 1, GpuQueue),
        Excluded("Runners/GpuJobQueue.Panels.cs", typeof(GpuJob), 1, GpuQueue),
        Excluded("Runners/GpuJobQueue.RunnerWait.cs", typeof(GpuJob), 2, GpuQueue),
        Excluded("Runners/GpuJobQueue.Sweep.cs", typeof(GpuJob), 1, GpuQueue),
        Excluded("Runners/GpuJobQueue.Textures.cs", typeof(GpuJob), 1, GpuQueue),
        Excluded(
            "Recognition/RecognitionQueue.cs",
            typeof(RecognitionJob),
            1,
            "a photo job the app did itself after the queue left it unserved is marked done in the app (progress display only); recognition jobs have no feed rows or pulse"),
        Excluded("Recognition/RecognitionQueue.Claim.cs", typeof(RecognitionJob), 1, RecognitionQueue),
        Excluded("Recognition/RecognitionQueue.DeploymentNotice.cs", typeof(Wall), 1, "Wall.DeploymentRunnerNoticeAt only (an unseen column)"),
        Excluded("Recognition/RecognitionQueue.End.cs", typeof(RecognitionJob), 2, RecognitionQueue),
        Excluded("Recognition/RecognitionQueue.Reattach.cs", typeof(RecognitionJob), 1, RecognitionQueue),
        Excluded("Recognition/RecognitionQueue.Report.cs", typeof(RecognitionJob), 1, RecognitionQueue),
        Excluded("Recognition/RecognitionQueue.Sweep.cs", typeof(RecognitionJob), 1, RecognitionQueue),
        Excluded("Runners/GpuJobQueue.Failures.cs", typeof(GpuRunnerFailure), 1, "runner failure retention, runner administration"),
        Excluded("WallTraining/Walls/TrainingWallConsents.cs", typeof(WallTrainingConsent), 3, TrainingConsent),
        Excluded("Visits/WallVisitService.cs", typeof(WallVisitLink), 2, "visit link redemption and expiry cleanup, never in the feed"),
        Excluded("Visits/View3DSessionStore.cs", typeof(WallVisitLink), 2, "3D view link redemption and expiry cleanup, never in the feed"),
        Excluded("Services/Membership/WallMembershipEnd.cs", typeof(WallVisitLink), 1, "a departing member's visitor links, never in the feed"),
    ];

    private static IEnumerable<FeedBulkSite> Demo()
    {
        const string clear = "Demo/DemoWallClear.cs";
        const string reason = "a demo refresh empties the wall: one wall.resync, appended by the clear in the refresh's transaction";
        (Type Entity, int Count)[] cleared =
        [
            (typeof(Attempt), 1), (typeof(BoulderRating), 1), (typeof(BoulderSetter), 1), (typeof(BoulderHold), 1),
            (typeof(Boulder), 2), (typeof(HoldLink), 1), (typeof(Hold), 2), (typeof(WallPanel), 1), (typeof(WallSegment), 1),
            (typeof(WallStyle), 1), (typeof(WallHoldType), 1), (typeof(WallGeometryTexture), 1), (typeof(WallGeometrySplat), 1),
            (typeof(WallGeometryModel), 1),
        ];
        return
        [
            .. cleared.Select(c => Resync(clear, c.Entity, c.Count, reason)),
            Excluded(clear, typeof(WallHoldProduct), 1, reason),
            Excluded(clear, typeof(HoldProductModel), 1, reason),
            Excluded(clear, typeof(Activity), 2, "the pseudonyms' and the Ghost's user-private training activity on the demo, deleted or moved off it (FeedCoverage: excluded)"),
            Excluded(clear, typeof(User), 1, "the demo's old made-up climbers: nobody signs in as one, and the clear's resync covers their names"),
            Excluded("Demo/DemoDates.cs", typeof(Wall), 1, "Wall.DemoDayShift only (an unseen column) on the source wall"),
        ];
    }

    private static FeedBulkSite Rows(string file, Type? entity, int count, string reason) => Site(file, entity, count, FeedBulkHandling.Rows, reason);

    private static FeedBulkSite Resync(string file, Type? entity, int count, string reason) => Site(file, entity, count, FeedBulkHandling.Resync, reason);

    private static FeedBulkSite Excluded(string file, Type? entity, int count, string reason) => Site(file, entity, count, FeedBulkHandling.Excluded, reason);

    // Files are named relative to Blocwerk.Core/, unless they name their project themselves.
    private static FeedBulkSite Site(string file, Type? entity, int count, FeedBulkHandling handling, string reason) =>
        new(file.StartsWith("Blocwerk.", StringComparison.Ordinal) ? file : Core + file, entity, count, handling, reason);
}
