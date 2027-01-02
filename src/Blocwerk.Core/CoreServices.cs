using Blocwerk.Core.Abstractions;
using Blocwerk.Core.AppleSignIn;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Assets.Backfill;
using Blocwerk.Core.Assets.Manifest;
using Blocwerk.Core.Assets.Resolution;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Detection.Enrichment;
using Blocwerk.Core.Detection.Gating;
using Blocwerk.Core.DeviceLinks;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Grades;
using Blocwerk.Core.HoldMoves;
using Blocwerk.Core.HoldStacks;
using Blocwerk.Core.LookOver;
using Blocwerk.Core.MarkerPlanning;
using Blocwerk.Core.Pulse;
using Blocwerk.Core.Redetect;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Apns;
using Blocwerk.Core.Services.HybridZoom;
using Blocwerk.Core.Services.PanelCrop;
using Blocwerk.Core.Services.Projects;
using Blocwerk.Core.Services.TopLogger;
using Blocwerk.Core.Telemetry;
using Blocwerk.Core.Visits;
using Blocwerk.Core.WhatsNew;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Blocwerk.Core.HoldScans;
using Blocwerk.Core.WallTraining;

namespace Blocwerk.Core;

public static class CoreServices
{
    public static IHostApplicationBuilder ConfigureCoreServices(
        this IHostApplicationBuilder builder,
        out BlocwerkSettings settings)
    {
        builder.Configuration
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
            .AddEnvironmentVariables();

        settings = new BlocwerkSettings(builder.Configuration);

        // Dev auto-login (BLOCWERK_DEV_USER) grants the dev user admin via DevWallAdminSeeder. Feed that
        // identifier into the effective AdminIdentifiers so the config-authoritative admin reconciliation
        // in CurrentUserService keeps the dev user an admin instead of revoking it on the next resolve.
        // Development only — in production BLOCWERK_DEV_USER is never honoured, so it must not grant admin.
        if (builder.Environment.IsDevelopment())
        {
            var devUser = Environment.GetEnvironmentVariable("BLOCWERK_DEV_USER");
            if (!string.IsNullOrWhiteSpace(devUser) && !settings.AdminIdentifiers.Contains(devUser))
            {
                settings.AdminIdentifiers.Add(devUser);
            }
        }

        var config = settings;
        builder.Services.AddSingleton(config);
        builder.Services.AddSingleton(builder.Configuration.GetSection(HoldMoveOptions.Section).Get<HoldMoveOptions>() ?? new HoldMoveOptions());
        builder.Services.AddSingleton(builder.Configuration.GetSection(WallCreationOptions.Section).Get<WallCreationOptions>() ?? new WallCreationOptions());
        builder.Services.AddSingleton(builder.Configuration.GetSection(Gyms.GymCreationOptions.Section).Get<Gyms.GymCreationOptions>() ?? new Gyms.GymCreationOptions());
        builder.Services.AddSingleton(builder.Configuration.GetSection(HoldSamenessOptions.Section).Get<HoldSamenessOptions>() ?? new HoldSamenessOptions());

        // The "this server is about to be replaced" notice. A singleton for the same reason and with
        // the same single-instance caveat: it is one fact about this process, read by every circuit
        // and by the anonymous /alive beacon.
        builder.Services.AddSingleton<IMaintenanceAnnouncer, MaintenanceAnnouncer>();

        // The persisting mutation log (Phase A: capture only). The ambient batch tracker is a
        // singleton because its "current batch" lives in an AsyncLocal that flows with the call
        // chain; the interceptor reads it and writes journal rows into the same SaveChanges as the
        // effect. Registered as both the concrete type (the interceptor takes it) and IChangeJournal
        // (callers open batches through it). Runs alongside FeedInterceptor — both fire.
        // The registry factory is a LAZY delegate (resolved only when a wall-update batch is opened/sealed),
        // so building the singleton never resolves RootDbContextFactory — which would otherwise cycle back
        // through the DbContextOptions → ChangeJournalInterceptor → ChangeJournal. RootDbContextFactory is
        // session-less (no kiosk scoping) and safe for a singleton to use; its contexts still carry the
        // capture interceptor, but the registry writes touch only ChangeJournalBatch, which is not journalled.
        builder.Services.AddSingleton<ChangeJournal>(sp =>
            new ChangeJournal(() => sp.GetRequiredService<RootDbContextFactory>().CreateDbContext()));
        builder.Services.AddSingleton<IChangeJournal>(sp => sp.GetRequiredService<ChangeJournal>());
        builder.Services.AddSingleton<ChangeJournalInterceptor>();

        // Phase B/C of the mutation log: revert a captured batch (inverse apply + precondition guard),
        // and export/replay batches to another environment (dev-gated endpoint). Scoped, since they
        // resolve the scoped context factory; the revert/replay writes are themselves journalled.
        builder.Services.AddScoped<ChangeJournalReverter>();
        builder.Services.AddScoped<ChangeJournalExporter>();
        builder.Services.AddScoped<ChangeJournalReplayer>();
        builder.Services.AddScoped<IChangeJournalAdminService, ChangeJournalAdminService>();
        builder.Services.AddScoped<Services.ScanView.Transfer.IScanViewTransferService, Services.ScanView.Transfer.ScanViewTransferService>();

        // Web Push. VAPID credentials are bound from the top-level "Vapid" section (env VAPID__SUBJECT,
        // VAPID__PUBLICKEY, VAPID__PRIVATEKEY). Missing/empty keys are NOT an error: the service becomes
        // a no-op and PushSenderBackgroundService logs one warning at startup. The service is a singleton
        // because it feeds a shared bounded channel that the background sender drains off the request
        // thread — recipient resolution stays inline, the outbound HTTP does not.
        var vapidOptions = builder.Configuration.GetSection("Vapid").Get<VapidOptions>() ?? new VapidOptions();
        vapidOptions.Suppressed = settings.Staging;
        builder.Services.AddSingleton(vapidOptions);
        builder.Services.AddSingleton<PushSendQueue>();
        builder.Services.AddSingleton<IPushNotificationService, PushNotificationService>();
        builder.Services.AddHostedService<PushSenderBackgroundService>();

        // APNs, the companion app's channel behind the same notify calls (env APNS__KEYID, APNS__TEAMID,
        // APNS__PRIVATEKEY, optional APNS__TOPIC). Without a key it stores device tokens and sends nothing.
        builder.Services.AddApns(builder.Configuration, settings.Staging);

        // Fires deploy notifications once, and ONLY on a genuine new build (entry-assembly MVID vs a
        // persisted marker — a restart notifies no one). A routine deploy notifies site admins only; a
        // maintenance deploy (Deploy:MaintenanceWindow flag OR a touched keys/maintenance-window marker)
        // broadcasts "app back online" to all subscribers instead. See DeployNotificationService.
        builder.Services.AddHostedService<DeployNotificationService>();

        // Registers DbContextOptions<BlocwerkDbContext> (singleton) and EF's own factory. The
        // IDbContextFactory<BlocwerkDbContext> registration is then REPLACED below, so nothing
        // resolves EF's unstamped factory by accident.
        builder.Services.AddSingleton<SlowCommandInterceptor>();
        builder.Services.AddDbContextFactory<BlocwerkDbContext>((sp, options) =>
        {
            options.UseNpgsql(config.Postgres.ConnectionString);
            options.AddInterceptors(sp.GetRequiredService<SlowCommandInterceptor>());
            options.AddInterceptors(sp.GetRequiredService<ChangeJournalInterceptor>());
            options.AddInterceptors(sp.GetRequiredService<FeedInterceptor>());
            options.AddInterceptors(sp.GetRequiredService<WallPulseInterceptor>());
        });

        // Kiosk wall scoping is stamped on EVERY context, centrally, at creation — see
        // KioskScopedDbContextFactory for why it cannot be left to the individual services.
        // Scoped, because the kiosk state belongs to the request/circuit; singletons that need a
        // context outside any session take RootDbContextFactory instead.
        builder.Services.AddSingleton(config.HiddenAccounts);
        Moderation.ProhibitedWordList.Current = config.ProhibitedWords;
        builder.Services.AddSingleton<RootDbContextFactory>();
        builder.Services.AddScoped<IDbContextFactory<BlocwerkDbContext>, KioskScopedDbContextFactory>();
        builder.Services.AddScoped<Access.ActingUser>();
        builder.Services.AddScoped<Access.AnonymousRequestMark>();
        builder.Services.AddSingleton(Access.PublicWallsSwitch.Of(config.PublicWalls));
        builder.Services.AddSingleton<PublicOnlyDbContextFactory>();
        builder.Services.AddSingleton<Public.PublicVideoAccess>();
        builder.Services.AddSingleton<Public.PublicWallPages>();
        builder.Services.AddSingleton<Public.PublicGymReader>();
        Public.GuestNameServices.AddGuestNames(builder.Services);

        // The plain scoped BlocwerkDbContext resolves the factory from the SAME scope, so it is
        // stamped by the line above too. Both creation paths are covered by that one decorator.
        builder.Services.AddScoped(sp =>
        {
            var factory = sp.GetRequiredService<IDbContextFactory<BlocwerkDbContext>>();
            return factory.CreateDbContext();
        });

        builder.Services.AddScoped<IActivityLogService, ActivityLogService>();
        // The volume cap on the app's one unauthenticated write. A SINGLETON, because the counters
        // have to outlive the circuit that made the writes — a per-circuit one would reset every
        // time the tablet reloaded, which is exactly the thing a spammer would do.
        builder.Services.AddSingleton<KioskAnonymousSettingThrottle>();
        builder.Services.AddScoped<IBoulderService, BoulderService>();
        builder.Services.AddScoped<IGradeDisputeReader, GradeDisputeReader>();
        builder.Services.AddScoped<IGradeVoteService>(s => new GradeVoteService(
            s.GetRequiredService<IDbContextFactory<BlocwerkDbContext>>(),
            s.GetRequiredService<ICurrentUserService>(),
            s.GetRequiredService<ILogger<GradeVoteService>>(),
            s.GetService<IPushNotificationService>()));
        builder.Services.AddScoped<IGradeDisputeThreadService, GradeDisputeThreadService>();
        builder.Services.AddScoped<Gyms.ISectionStyleService, Gyms.SectionStyleService>();
        builder.Services.AddScoped<Gyms.IGymPreferenceService, Gyms.GymPreferenceService>();
        builder.Services.AddScoped<Demo.DemoWallCopy>();
        builder.Services.AddScoped<Demo.IDemoAdminService, Demo.DemoAdminService>();
        builder.Services.AddScoped<IWallStyleService, WallStyleService>();
        builder.Services.AddScoped<IWallHoldTypeService, WallHoldTypeService>();
        builder.Services.AddSingleton<Services.HoldProducts.Shapes.HoldModelFiles>();
        builder.Services.AddScoped<Services.HoldProducts.IHoldProductService, Services.HoldProducts.HoldProductService>();
        builder.Services.AddScoped<Services.HoldProducts.IHoldProductAdminService, Services.HoldProducts.HoldProductAdminService>();
        builder.Services.AddScoped<Services.HoldProducts.IWallHoldProductService, Services.HoldProducts.WallHoldProductService>();
        builder.Services.AddScoped<IBoulderFeedbackService, BoulderFeedbackService>();
        builder.Services.AddScoped<IBoulderProjectService, BoulderProjectService>();
        builder.Services.AddScoped<IAttemptService, AttemptService>();
        builder.Services.AddScoped<ICommentService, CommentService>();
        builder.Services.AddScoped<IContentReportService, ContentReportService>();
        builder.Services.AddScoped<Attention.IAttentionService, Attention.AttentionService>();
        builder.Services.AddScoped<IUserSuspensionService, UserSuspensionService>();
        builder.Services.AddSingleton<IAccountSessionStates, AccountSessionStates>();
        builder.Services.AddScoped<ISignOutEverywhereService, SignOutEverywhereService>();
        builder.Services.AddScoped<IUserBlockService, UserBlockService>();
        builder.Services.AddScoped<ITermsService, TermsService>();
        builder.Services.AddScoped<Public.IPublicWallNoticeService, Public.PublicWallNoticeService>();
        builder.Services.AddSingleton<IBetaVideoStorage, FileSystemBetaVideoStorage>();
        builder.Services.AddSingleton<IVideoTranscoder, FfmpegVideoTranscoder>();
        builder.Services.AddScoped<IBetaVideoService, BetaVideoService>();
        builder.Services.AddScoped<BetaVideoQuota>();
        builder.Services.AddWallTraining();
        builder.Services.AddHoldScans();
        builder.Services.AddHostedService<UploadHousekeepingWorker>();

        // Beta-video normalization: every upload is stored verbatim and then re-encoded to a
        // universally playable MP4 off the request thread. The signal is the "work is waiting" nudge
        // (a singleton, produced by uploads and the admin re-encode); the normalizer is the shared
        // unit of work; the hosted service is the single, low-priority consumer that drains Pending
        // clips one at a time. All singletons, so the worker takes RootDbContextFactory (no session).
        builder.Services.AddSingleton<BetaVideoNormalizationSignal>();
        builder.Services.AddSingleton<BetaVideoCleaner>();
        builder.Services.AddSingleton<BetaVideoNormalizer>();
        builder.Services.AddHostedService<BetaVideoNormalizationService>();
        builder.Services.AddSingleton<IWallImageStorage, FileSystemWallImageStorage>();
        builder.Services.AddSingleton<FileSystemImageVariantCache>();
        builder.Services.AddSingleton<IImageVariantCache>(sp => sp.GetRequiredService<FileSystemImageVariantCache>());
        builder.Services.AddSingleton<IImageVariantEraser>(sp => sp.GetRequiredService<FileSystemImageVariantCache>());

        // The hashed asset routes (/api/walls/{w}/a/{sha}): sha to row, under the wall's own gate.
        builder.Services.AddSingleton(new FileHashMemo());
        builder.Services.AddSingleton<VerifiedBlobMemo>();
        builder.Services.AddScoped<IAssetResolver, AssetResolver>();
        builder.Services.AddScoped<IAssetHashReader, AssetHashReader>();
        builder.Services.AddScoped<IPhotoShapeReader, PhotoShapeReader>();

        // Their manifest (/api/walls/{w}/manifest) and the device's cache partition (/api/me/cache-partition).
        builder.Services.AddWallManifest();

        builder.Services.AddScoped<IWallImageService, WallImageService>();
        builder.Services.AddScoped<Services.DeviceWrites.DeviceWriteReceiptService>();
        builder.Services.AddScoped<IWallTemperatureService, WallTemperatureService>();
        // API-key MINTING is blocked for kiosk sessions on the service, not just in the UI: the
        // pages that mint keys are interactive components calling straight into this service inside
        // the circuit, where no route middleware runs. Hosts without an HTTP layer (tests, tooling)
        // register no IKioskContext and get the bare service.
        builder.Services.AddScoped<ApiKeyService>();
        builder.Services.AddScoped<IApiKeyService>(sp =>
        {
            var inner = sp.GetRequiredService<ApiKeyService>();
            var kioskContext = sp.GetService<IKioskContext>();
            return kioskContext is null
                ? inner
                : new KioskGuardedApiKeyService(inner, kioskContext, sp.GetService<IApiKeySessionContext>());
        });
        builder.Services.AddScoped<IKioskService, KioskService>();
        builder.Services.AddScoped<IWallVisitService, WallVisitService>();
        builder.Services.AddSingleton<VisitGrantCheck>();
        builder.Services.AddScoped<Services.Membership.IWallMembershipService, Services.Membership.WallMembershipService>();
        builder.Services.AddScoped<IDeviceLinkService, DeviceLinkService>();
        builder.AddAppleSignIn();
        builder.Services.AddScoped<Visits.View3DSessionStore>();
        builder.Services.AddScoped<IWallSegmentService, WallSegmentService>();
        builder.Services.AddScoped<IWallGlyphService, WallGlyphService>();
        builder.Services.AddScoped<IHoldOutlineUpgradeService, HoldOutlineUpgradeService>();
        builder.Services.AddScoped<IHoldShapeCleanupService, HoldShapeCleanupService>();
        builder.Services.AddScoped<IHoldStackService, HoldStackService>();
        builder.Services.AddScoped<IHoldDuplicateService, HoldDuplicateService>();
        builder.Services.AddScoped<IHoldMergeSplitService, HoldMergeSplitService>();
        builder.Services.AddScoped<IPanelRedetectService, PanelRedetectService>();
        builder.Services.AddScoped<IWallLookOverService, WallLookOverService>();
        builder.Services.AddScoped<ILinkedHoldWinnerService, LinkedHoldWinnerService>();
        builder.Services.AddSingleton<IHoldColorProposer, HoldColorProposer>();
        builder.Services.AddScoped<IHoldColorProposalService, HoldColorProposalService>();
        builder.Services.AddScoped<IHoldFootprintService, HoldFootprintService>();
        builder.Services.AddScoped<IHoldTexturePlacementService, HoldTexturePlacementService>();
        builder.Services.AddScoped<IHoldProtrusionService, HoldProtrusionService>();
        builder.Services.AddScoped<IWallVolumeService, WallVolumeService>();

        // Hybrid zoom (experimental, off by default: HybridZoom__Enabled=true): a zoomed panel view swaps in a sharper
        // close-up from the 3D capture's photos, warped onto the panel.
        builder.Services.AddSingleton(builder.Configuration.GetSection(HybridZoomOptions.Section).Get<HybridZoomOptions>() ?? new HybridZoomOptions());
        builder.Services.AddSingleton<HybridZoomCache>();
        builder.Services.AddScoped<IHybridZoomService, HybridZoomService>();
        builder.Services.AddScoped<Services.ScanView.IScanViewService, Services.ScanView.ScanViewService>();

        // Multi-view hold proposals: the first AVAILABLE detector wins (runner detection goes through the follow-up step).
        builder.Services.AddScoped<ICaptureHoldDetector, InAppCaptureHoldDetector>();
        builder.Services.AddScoped<IHoldProposalService, HoldProposalService>();
        builder.Services.AddSingleton<HoldSearchJobs>();
        builder.Services.AddSingleton<Recognition.Live.RecognitionPreviews>();
        builder.Services.AddHostedService<InitialPhotoResumer>();
        builder.Services.AddScoped<IHoldSearchService, HoldSearchService>();
        builder.Services.AddScoped<IHoldLinkSuggestionService, HoldLinks.HoldLinkSuggestionService>();
        builder.Services.AddSingleton<HoldRefinementQueue>();
        builder.Services.AddSingleton<IHoldRefinementQueue>(sp => sp.GetRequiredService<HoldRefinementQueue>());
        builder.Services.AddHostedService(sp => sp.GetRequiredService<HoldRefinementQueue>());
        builder.Services.AddScoped<IWallPhotoPrivacyService, WallPhotoPrivacyService>();
        builder.Services.AddSingleton<EarlierPhotos.RemovedPhotoFiles>();
        builder.Services.AddSingleton<EarlierPhotos.GalleryCopies>();
        builder.Services.AddScoped<EarlierPhotos.IEarlierPhotoService, EarlierPhotos.EarlierPhotoService>();
        builder.Services.AddScoped<EarlierPhotos.IEarlierPhotoAdministration, EarlierPhotos.EarlierPhotoService>();

        // In-app glyph capture: photos in, 3D model out, computed by the GEOMETRYSERVICE__URL worker.
        builder.Services.AddWallCapture();

        // Read once now, so a bad SCAN__MINFREEDISKGB stops the start instead of the first upload.
        _ = Capture.Scan.ScanUploadOptions.Bind(builder.Configuration);

        // Content hashes of rows stored before they were stamped: blobs in SQL, files under an xmin guard (needs both stores).
        builder.Services.AddContentHashBackfill(builder.Configuration);

        // "Update panels + 3D": one drop per wall visit drives the capture and the panel update (see WallRefreshWorker).
        builder.Services.AddWallRefresh();
        builder.Services.AddScoped<IProgressionService, ProgressionService>();
        builder.Services.AddScoped<ITrainingService, TrainingService>();
        builder.Services.AddScoped<Services.Activities.IActivityDeletionService, Services.Activities.ActivityDeletionService>();
        builder.Services.AddScoped<Services.Activities.ILogMoveService, Services.Activities.LogMoveService>();
        builder.Services.AddScoped<Services.Sessions.IPastSessionChangeService, Services.Sessions.PastSessionChangeService>();
        builder.Services.AddScoped<ISessionService, SessionService>();
        builder.Services.AddScoped<Blocwerk.Core.Services.Sessions.SessionAutoStart>();
        builder.Services.AddScoped<Services.Health.IHealthTimeService, Services.Health.HealthTimeService>();
        builder.Services.AddScoped<Services.Activities.IEffortStatisticsService, Services.Activities.EffortStatisticsService>();
        builder.Services.AddScoped<IAccountMergeService, AccountMergeService>();
        builder.Services.AddScoped<IAccountDeletionService, AccountDeletionService>();
        builder.Services.AddScoped<IAdminDashboardService, AdminDashboardService>();
        builder.Services.AddScoped<IAccountPriorityService, AccountPriorityService>();
        builder.Services.AddScoped<IDbStatsService, DbStatsService>();

        // Password login: the hasher is stateless (singleton); the credential/lookup service is scoped
        // like the other DB services.
        builder.Services.AddSingleton<IPasswordService, PasswordService>();
        builder.Services.AddScoped<IPasswordLoginService, PasswordLoginService>();

        // Per-user, persisted brute-force lockout shared by the password and TOTP login endpoints.
        builder.Services.AddScoped<ILoginLockoutService, LoginLockoutService>();

        // Outgoing SMTP mail. Stateless (a MailKit client is created per send), so a singleton.
        // Not wired to any feature yet — callers gate on IEmailSender.IsConfigured.
        builder.Services.AddSingleton<IEmailSender, EmailSender>();

        // Reusable email verification codes (verify-email now; password-reset + signup later). Scoped
        // like the other DB services; codes are stored hashed and rate-limited per (email, purpose).
        builder.Services.AddScoped<IEmailVerificationService, EmailVerificationService>();

        // Polls the DB for the "how many exist now" telemetry gauges (walls, boulders, users...).
        builder.Services.AddHostedService<TelemetryStatsCollector>();

        // The durable live-update feed (outbox): reads, retention, the horizon-lag gauge, the interceptor and the hub.
        // No mapper is registered yet (PR 1.2b/c), so nothing writes rows.
        builder.Services.AddWallFeed();
        builder.Services.AddWallPulse();

        // Post-detection hold outlines/fingerprints (all walls) and glyph metrics (glyph walls). Its CV
        // dependencies come from the HoldDetection project and are optional; stateless, so a singleton.
        builder.Services.AddSingleton<IHoldEnrichmentService, HoldEnrichmentService>();

        // One process-wide limit on heavy image recognition, shared by circuits and background jobs (HoldDetection:MaxConcurrentRuns).
        builder.Services.AddSingleton<IImageRecognitionGate>(services => new ImageRecognitionGate(
            services.GetRequiredService<BlocwerkSettings>().HoldDetection, services.GetRequiredService<ILogger<ImageRecognitionGate>>()));

        builder.Services.AddScoped<IWallService, WallService>();
        builder.Services.AddScoped<Public.IPublicWallService, Public.PublicWallService>();
        builder.Services.AddScoped<Public.AccessRequests.IWallAccessRequestService, Public.AccessRequests.WallAccessRequestService>();
        builder.Services.AddSingleton<Public.PublicWallList>();
        builder.Services.AddScoped<Gyms.IGymService, Gyms.GymService>();
        builder.Services.AddScoped<Gyms.IGymInvitationService, Gyms.GymService>();
        builder.Services.AddScoped<Gyms.IGymRequestService, Gyms.GymRequestService>();
        builder.Services.AddScoped<Allowances.IWallAllowanceService, Allowances.WallAllowanceService>();
        builder.Services.AddScoped<Gyms.IGymClaimService, Gyms.GymClaimService>();
        builder.Services.AddScoped<Gyms.IGymHandOverService, Gyms.GymHandOverService>();
        builder.Services.AddScoped<Gyms.IGymWallService, Gyms.GymWallService>();
        builder.Services.AddScoped<Gyms.IGymSectionService, Gyms.GymSectionService>();
        builder.Services.AddScoped<Gyms.Levels.IGymGradeLevelService, Gyms.Levels.GymGradeLevelService>();
        builder.Services.AddScoped<Gyms.Plan.ISettingPlanService, Gyms.Plan.SettingPlanService>();
        builder.Services.AddSingleton<Gyms.Plan.SettingPlanRunner>();
        builder.Services.AddHostedService<Gyms.Plan.SettingPlanWorker>();
        builder.Services.AddScoped<Gyms.Map.IGymMapService, Gyms.Map.GymMapService>();
        builder.Services.AddScoped<Gyms.Map.IGymPlanPictureService, Gyms.Map.GymPlanPictureService>();
        builder.Services.AddScoped<Gyms.IGymBarService, Gyms.GymBarService>();
        builder.Services.AddScoped<Gyms.IGymReportService, Gyms.GymReportService>();
        builder.Services.AddScoped<Gyms.ISectionBoulderService, Gyms.SectionBoulderService>();
        builder.Services.AddScoped<Gyms.IGymAscentService, Gyms.GymAscentService>();
        builder.Services.AddScoped<Services.Inventory.IWallHoldInventoryReader, Services.Inventory.WallHoldInventoryReader>();
        builder.Services.AddWall3DView();
        builder.Services.AddReleaseNotes();
        builder.Services.AddMarkerPlanning();
        builder.Services.AddScoped<IWallPanelService, WallPanelService>();
        builder.Services.AddScoped<IPanelCropService, PanelCropService>();
        builder.Services.AddScoped<IWallBigUpdateService, WallBigUpdateService>();
        builder.Services.AddScoped<WallUndo.IWallUndoService, WallUndo.WallUndoService>();
        builder.Services.AddScoped<IWallUpdateSessionService, WallUpdateSessionService>();

        // The wall update's optional shape step: the run outlives its circuit/request, so the runner is a
        // singleton on the root context factory; every check happens in the scoped service before it.
        builder.Services.AddSingleton<WallShapeRecognitionRunner>();
        builder.Services.AddScoped<IWallUpdateShapeService, WallUpdateShapeService>();
        builder.Services.AddHostedService<WallShapeRecognitionResumer>();

        ConfigureTopLogger(builder);

        return builder;
    }

    /// <summary>
    /// True when the exception indicates Postgres is not yet available (still starting/recovering or
    /// not accepting connections) — a transient startup condition worth retrying, as opposed to a
    /// real migration/schema error which must fail loudly.
    /// </summary>
    private static bool IsDatabaseUnavailable(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is Npgsql.PostgresException pg)
            {
                // 57xxx = operator intervention (incl. 57P03 "the database system is starting up");
                // 08xxx = connection exceptions. Any other SQL state (e.g. a real 42xxx migration
                // error) must NOT be retried.
                return pg.SqlState.StartsWith("57", StringComparison.Ordinal)
                    || pg.SqlState.StartsWith("08", StringComparison.Ordinal);
            }

            if (e is Npgsql.NpgsqlException)
            {
                // Socket/connection failure — Postgres isn't accepting connections yet.
                return true;
            }
        }

        return false;
    }

    public static IHost ConfigureCoreApplication(this IHost app)
    {
        using var scope = app.Services.CreateScope();
        var env = scope.ServiceProvider.GetRequiredService<IHostEnvironment>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<BlocwerkDbContext>>();
        Moderation.ProhibitedWordList.Current.WarnUnmatchable(logger);

        try
        {
            var db = scope.ServiceProvider.GetRequiredService<BlocwerkDbContext>();

            // After a host reboot the Docker daemon restarts containers in arbitrary order (compose
            // depends_on does NOT apply on reboot), so Postgres may still be doing crash recovery
            // (57P03 "the database system is starting up") or not yet accepting connections. Retry
            // the migration instead of crashing the whole app on that transient condition.
            const int maxDbWaitAttempts = 30;
            var attempt = 0;
            while (true)
            {
                try
                {
                    db.Database.Migrate();
                    break;
                }
                catch (Exception ex) when (!env.IsDevelopment() && attempt < maxDbWaitAttempts && IsDatabaseUnavailable(ex))
                {
                    attempt++;
                    logger.LogWarning("Database not ready yet (attempt {Attempt}/{Max}): {Message}. Retrying in 5s…",
                        attempt, maxDbWaitAttempts, ex.Message);
                    System.Threading.Thread.Sleep(TimeSpan.FromSeconds(5));
                }
            }
        }
        catch (Exception ex) when (env.IsDevelopment())
        {
            // Keep the app starting under hot reload even if the dev Postgres is momentarily down.
            logger.LogWarning(ex, "Skipping EF migrations in Development (is the dev Postgres running?).");
        }

        if (env.IsDevelopment())
        {
            // One-time clone of a configured source (e.g. production) into the isolated dev DB.
            try
            {
                var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<BlocwerkDbContext>>();
                var settings = scope.ServiceProvider.GetRequiredService<BlocwerkSettings>();
                DevDataImporter.ImportIfNeededAsync(factory, settings, logger).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Dev data import failed; continuing with the current dev database contents.");
            }

            // Make the configured dev user (BLOCWERK_DEV_USER) an admin of every wall so local
            // testing can see and administer all walls without hand-seeding membership.
            try
            {
                var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<BlocwerkDbContext>>();
                DevWallAdminSeeder.SeedIfNeededAsync(factory, logger).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Dev wall-admin seed failed; continuing without all-wall admin.");
            }
        }

        // The feed's epoch, before any reader starts (and after the dev clone above). A restored database's transaction
        // ids come from another cluster's xid space, so the feed is truncated and a new epoch makes every old cursor resync.
        try
        {
            scope.ServiceProvider.GetRequiredService<IWallFeed>().InitializeAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Feed epoch check failed; the feed retries it on its first read.");
        }

        // Reconstruct Activity rows for any events that predate the activity model, and link (or, for a deleted attempt,
        // delete) the attempt entries written before they carried the attempt. Idempotent: no-ops once all are done.
        try
        {
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<BlocwerkDbContext>>();
            ActivityBackfill.RunIfNeededAsync(factory, logger).GetAwaiter().GetResult();
            AttemptActivityBackfill.RunIfNeededAsync(factory, logger).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Activity backfill failed; existing events remain ungrouped until the next start.");
        }

        // One-time, journalled reconciliation of linked holds' shared properties (colour, material, usage, grip
        // type, kickboard): defaults fill from the twin, conflicts go to the wall's winner panel. Per wall, once.
        try
        {
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<BlocwerkDbContext>>();
            var journal = scope.ServiceProvider.GetRequiredService<IChangeJournal>();
            LinkedHoldSyncStartup.RunIfNeededAsync(factory, journal, logger).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Linked-hold startup sync failed; it runs again on the next start.");
        }

        // One-time: a wall whose current generation was applied before holds the update could not find were marked
        // gets them marked now (and their look-over findings), from what that update recorded. Per wall, once.
        try
        {
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<BlocwerkDbContext>>();
            KeptHoldBackfill.RunIfNeededAsync(factory, scope.ServiceProvider.GetService<IChangeJournal>(), logger).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Kept-hold backfill failed; it is retried on the next start.");
        }

        // One-time: a wall whose last update was applied before discarded detections were kept gets them back
        // from that update's journal batch, so they can still be added as holds in the look-over.
        try
        {
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<BlocwerkDbContext>>();
            DiscardedDetectionBackfill.RunIfNeededAsync(factory, logger).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Discarded-detection backfill failed; it is retried on the next start.");
        }

        // Propagate appearance (Color/Material/Category/HandType) across linked holds so every copy of
        // one physical hold matches its most-central source. Idempotent (write-if-changed), so it is
        // safe to run on every start and no-ops once all components are converged.
        try
        {
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<BlocwerkDbContext>>();
            HoldPropertyBackfill.RunIfNeededAsync(factory, logger).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Hold appearance backfill failed; linked holds may stay out of sync until the next start.");
        }

        // Converge every wall onto the big-wall model: seed a (0,0) center panel from Wall.Photo,
        // re-parent current-generation unassigned holds onto it,
        // and discard any in-flight single-image staged edit. Idempotent, so it is
        // safe to run on every start and no-ops once converged. Replaces the removed EnableMultiImage
        // toggle for existing walls (the upload path handles new walls inline).
        try
        {
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<BlocwerkDbContext>>();
            WallCenterPanelConvergence.RunIfNeededAsync(factory, logger).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Wall center-panel converge failed; walls remain on the pre-converge shape until the next start.");
        }

        return app;
    }

    private static void ConfigureTopLogger(IHostApplicationBuilder builder)
    {
        // The TopLogger import is gone: its settings are read from nowhere, so it is off for everybody. What is left of it
        // here only removes a stored connection.
        var topLoggerSettings = new TopLoggerSettings();
        builder.Services.AddSingleton(topLoggerSettings);

        // Paces + stamps a browser User-Agent on the typed GraphQL client's requests.
        builder.Services.AddTransient<PacingHandler>();

        // Direct refresh call: the refresh token doubles as the Bearer header (see TopLoggerAuthService).
        builder.Services.AddHttpClient(TopLoggerAuthService.RefreshHttpClientName, client =>
        {
            if (!string.IsNullOrWhiteSpace(topLoggerSettings.UserAgent))
            {
                client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", topLoggerSettings.UserAgent);
            }
        });

        builder.Services.AddHttpClient<ITopLoggerGraphQlClient, TopLoggerGraphQlClient>()
            .AddHttpMessageHandler<PacingHandler>();

        builder.Services.AddScoped<ITopLoggerAuthService, TopLoggerAuthService>();
        builder.Services.AddScoped<ITopLoggerApiClient, TopLoggerApiClient>();
        builder.Services.AddScoped<ITopLoggerImportService, TopLoggerImportService>();
        builder.Services.AddScoped<StoredTopLoggerService>();
    }
}
