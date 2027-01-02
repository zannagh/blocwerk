using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Blocwerk.Core.Data;

public partial class BlocwerkDbContext : DbContext
{
    public Guid CurrentUserId { get; set; } = Guid.Empty;

    /// <summary>
    /// The single wall a kiosk tablet is registered to, or null for every ordinary session. When set,
    /// the <see cref="Wall"/> query filter narrows to that wall ON TOP of the member check.
    /// </summary>
    /// <remarks>
    /// <para><b>What this actually covers, and what it does not.</b> <see cref="Wall"/> is the ONLY
    /// entity in the solution with a query filter, so this gate applies to <see cref="Walls"/> and to
    /// navigations that traverse it — nothing more. A query that starts at
    /// <see cref="Boulders"/>, <see cref="WallMembers"/>, <see cref="Holds"/>, <see cref="Attempts"/>
    /// or any other set reaches rows on any wall, and so does anything calling
    /// <c>IgnoreQueryFilters()</c> — which the owner branches of <c>WallAdminGuard</c> deliberately
    /// do. It is therefore NOT true that "a kiosk session can never reach another wall" by virtue of
    /// this property alone: it is one layer, and the authorisation guards
    /// (<c>WallAdminGuard.EnsureNotForeignWall</c>, <c>KioskGuard</c>) are the ones that make the
    /// claim hold for writes.</para>
    /// <para><b>Fail-open, not fail-closed.</b> Deliberately NOT set by hand inside services (unlike
    /// <see cref="CurrentUserId"/>, which ~40 methods stamp ad hoc): it is stamped centrally by
    /// <c>KioskScopedDbContextFactory</c> on every context it creates. That is what makes forgetting
    /// it unlikely, but it is not what makes forgetting it safe — a context built by any other route
    /// (the raw <c>RootDbContextFactory</c>, a test factory, a design-time context) is UNSTAMPED, and
    /// an unstamped kiosk context gets the ordinary filter, i.e. the gate is simply absent. An
    /// unstamped context is acceptable only where nothing depends on this gate; anywhere a kiosk
    /// restriction is being enforced, read <c>IKioskContext</c> as well, which is exactly what
    /// <c>KioskGuard</c> does.</para>
    /// <para>Note the asymmetry with <see cref="CurrentUserId"/>: <see cref="Guid.Empty"/> there
    /// DISABLES the member check (fail-open, by design for anonymous/share-token reads), whereas
    /// <see cref="Guid.Empty"/> here is NOT a second "disabled" value — no wall has an empty id, so
    /// setting it restricts the session to nothing at all. That is the deliberate fail-closed value
    /// for "this is a kiosk but its wall could not be determined".</para>
    /// </remarks>
    public Guid? KioskWallId { get; set; }

    public DbSet<User> Users => Set<User>();

    public DbSet<Wall> Walls => Set<Wall>();

    public DbSet<WallMember> WallMembers => Set<WallMember>();

    public DbSet<WallSegment> WallSegments => Set<WallSegment>();

    public DbSet<Hold> Holds => Set<Hold>();

    public DbSet<Boulder> Boulders => Set<Boulder>();

    public DbSet<BoulderHold> BoulderHolds => Set<BoulderHold>();

    public DbSet<Attempt> Attempts => Set<Attempt>();

    public DbSet<WallReset> WallResets => Set<WallReset>();

    public DbSet<ActivityLogEntry> ActivityLog => Set<ActivityLogEntry>();

    public DbSet<BoulderComment> BoulderComments => Set<BoulderComment>();

    public DbSet<BetaVideo> BetaVideos => Set<BetaVideo>();

    public DbSet<GradeProposal> GradeProposals => Set<GradeProposal>();

    public DbSet<BoulderRating> BoulderRatings => Set<BoulderRating>();

    public DbSet<BoulderFavorite> BoulderFavorites => Set<BoulderFavorite>();

    public DbSet<BoulderProject> BoulderProjects => Set<BoulderProject>();

    public DbSet<BoulderSetter> BoulderSetters => Set<BoulderSetter>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<HangboardSession> HangboardSessions => Set<HangboardSession>();

    public DbSet<PullupSession> PullupSessions => Set<PullupSession>();

    public DbSet<ClimbingSession> ClimbingSessions => Set<ClimbingSession>();

    public DbSet<Activity> Activities => Set<Activity>();

    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();

    public DbSet<WallTemperatureReading> WallTemperatureReadings => Set<WallTemperatureReading>();

    public DbSet<WallImage> WallImages => Set<WallImage>();

    public DbSet<WallPanel> WallPanels => Set<WallPanel>();

    public DbSet<HoldLink> HoldLinks => Set<HoldLink>();

    public DbSet<HoldGenerationLink> HoldGenerationLinks => Set<HoldGenerationLink>();

    public DbSet<BoulderHoldMove> BoulderHoldMoves => Set<BoulderHoldMove>();

    public DbSet<WallUpdateSession> WallUpdateSessions => Set<WallUpdateSession>();

    public DbSet<WallUpdateHoldDecision> WallUpdateHoldDecisions => Set<WallUpdateHoldDecision>();

    public DbSet<WallUpdateNeighbourDecision> WallUpdateNeighbourDecisions => Set<WallUpdateNeighbourDecision>();

    public DbSet<UserIdentity> UserIdentities => Set<UserIdentity>();

    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();

    public DbSet<EmailVerificationCode> EmailVerificationCodes => Set<EmailVerificationCode>();

    public DbSet<TopLoggerConnection> TopLoggerConnections => Set<TopLoggerConnection>();

    public DbSet<ExternalGym> ExternalGyms => Set<ExternalGym>();

    public DbSet<ExternalAscent> ExternalAscents => Set<ExternalAscent>();

    public DbSet<DeletedExternalAscent> DeletedExternalAscents => Set<DeletedExternalAscent>();

    public DbSet<UserGradeMapping> UserGradeMappings => Set<UserGradeMapping>();

    public DbSet<GymGradePoint> GymGradePoints => Set<GymGradePoint>();

    public DbSet<ChangeJournalBatch> ChangeJournalBatches => Set<ChangeJournalBatch>();

    public DbSet<ChangeJournalEntry> ChangeJournalEntries => Set<ChangeJournalEntry>();

    public DbSet<JournalBlob> JournalBlobs => Set<JournalBlob>();

    public BlocwerkDbContext(DbContextOptions<BlocwerkDbContext> options)
        : this(options, keepsTimeline: true)
    {
    }

    /// <summary>A context that does not keep capture timelines itself (the one that merges them, see <see cref="CaptureTimelineMerge"/>).</summary>
    private BlocwerkDbContext(DbContextOptions<BlocwerkDbContext> options, bool keepsTimeline)
        : base(options)
    {
        GivenOptions = options;
        KeepsTimeline = keepsTimeline;
    }

    /// <summary>The options this context was built with (before <see cref="OnConfiguring"/> added anything).</summary>
    internal DbContextOptions<BlocwerkDbContext> GivenOptions { get; }

    private bool KeepsTimeline { get; }

    public async Task SetCurrentUserAsync(ICurrentUserService currentUserService)
    {
        try
        {
            var user = await currentUserService.GetCurrentUserAsync();
            CurrentUserId = user.Id;
        }
        catch
        {
            CurrentUserId = Guid.Empty;
        }
    }

    /// <summary>Captures' stage timeline is kept by every context, whatever factory built it (see <see cref="CaptureTimelineInterceptor"/>).</summary>
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        // Last, and on every context: see GuestWriteInterceptor.
        optionsBuilder.AddInterceptors(Access.GuestWriteInterceptor.Instance, Access.SectionWriteInterceptor.Instance, Access.HiddenUserMarker.Instance);
        if (KeepsTimeline)
        {
            optionsBuilder.AddInterceptors(CaptureTimelineInterceptor.Instance, CaptureTimelineTransactionInterceptor.Instance);
        }
    }

    /// <summary>A context over the same database that does not keep capture timelines itself (it only merges them).</summary>
    internal BlocwerkDbContext CreateTimelineMergeContext() => new(GivenOptions, keepsTimeline: false);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        ConfigureUser(modelBuilder);
        ConfigureHoldScans(modelBuilder);
        ConfigureUserIdentity(modelBuilder);
        ConfigurePushSubscription(modelBuilder);
        ConfigureEmailVerificationCode(modelBuilder);
        ConfigureWall(modelBuilder);
        ConfigureWallMember(modelBuilder);
        ConfigureWallSegment(modelBuilder);
        ConfigureHold(modelBuilder);
        ConfigureBoulder(modelBuilder);
        ConfigureBoulderHold(modelBuilder);
        ConfigureAttempt(modelBuilder);
        ConfigureWallReset(modelBuilder);
        ConfigureActivityLog(modelBuilder);
        ConfigureBoulderComment(modelBuilder);
        ConfigureBetaVideo(modelBuilder);
        ConfigureGradeProposal(modelBuilder);
        ConfigureGradeVote(modelBuilder);
        ConfigureGradeDiscussions(modelBuilder);
        ConfigureStyleVote(modelBuilder);
        ConfigureGradeLevels(modelBuilder);
        ConfigureRecoveryCode(modelBuilder);
        ConfigureBoulderRating(modelBuilder);
        ConfigureBoulderFavorite(modelBuilder);
        ConfigureBoulderProject(modelBuilder);
        ConfigureBoulderSetter(modelBuilder);
        ConfigureHiddenAccounts(modelBuilder);
        ConfigureFormerGuests(modelBuilder);
        ConfigureAccessRequests(modelBuilder);
        ConfigureGyms(modelBuilder);
        ConfigureGymMaps(modelBuilder);
        ConfigureGymPreferences(modelBuilder);
        ConfigureResetPlans(modelBuilder);
        ConfigureActivity(modelBuilder);
        ConfigureApiKey(modelBuilder);
        ConfigureWallTemperatureReading(modelBuilder);
        ConfigureWallImage(modelBuilder);
        ConfigureWallPanel(modelBuilder);
        ConfigureHoldLink(modelBuilder);
        ConfigureHoldGenerationLink(modelBuilder);
        ConfigureBoulderHoldMove(modelBuilder);
        ConfigureChangeJournal(modelBuilder);
        ConfigureWallUpdateSession(modelBuilder);
        ConfigureWallUndo(modelBuilder);
        ConfigureRelocationProposals(modelBuilder);
        ConfigureUpdateExceptions(modelBuilder);
        ConfigureReviewAnswers(modelBuilder);
        ConfigureShapeProposals(modelBuilder);
        ConfigureTopLogger(modelBuilder);
        ConfigureGlyphGeometry(modelBuilder);
        ConfigureWallCapture(modelBuilder);
        ConfigureWallGeometrySplat(modelBuilder);
        ConfigureGpuRunners(modelBuilder);
        ConfigureWallTraining(modelBuilder);
        ConfigureTrainingConsents(modelBuilder);
        ConfigureWallStyles(modelBuilder);
        ConfigureWallHoldTypes(modelBuilder);
        ConfigureHoldProducts(modelBuilder);
        ConfigureWallHoldProducts(modelBuilder);
        ConfigureHoldProductModels(modelBuilder);
        ConfigureRecognitionJobs(modelBuilder);
        ConfigureHoldOutlineUpgrade(modelBuilder);
        ConfigureHoldDuplicates(modelBuilder);
        ConfigureHoldPlacement(modelBuilder);
        ConfigureMarkerPlan(modelBuilder);
        ConfigureWallVolumes(modelBuilder);
        ConfigureHoldProposals(modelBuilder);
        ConfigureWallRefresh(modelBuilder);
        ConfigureHoldLinkSuggestions(modelBuilder);
        ConfigureReplayKeys(modelBuilder);
        ConfigurePanelCrops(modelBuilder);
        ConfigureRemovedPhotos(modelBuilder);
        ConfigureLookOver(modelBuilder);
        ConfigureDemoLookOver(modelBuilder);
        ConfigureCaptureDetections(modelBuilder);
        ConfigureFeed(modelBuilder);
        ConfigureVisitLinks(modelBuilder);
        ConfigureDeviceLinks(modelBuilder);
        ConfigureAppleSignIn(modelBuilder);
        ConfigureApns(modelBuilder);
        ConfigureReports(modelBuilder);
        ConfigureBlocks(modelBuilder);
        ConfigureDeviceWrites(modelBuilder);
        ConfigureWallScans(modelBuilder);
        ConfigureScanView(modelBuilder);
        ConfigurePublicOnlySets(modelBuilder);
    }

    private static void ConfigureTopLogger(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TopLoggerConnection>(entity =>
        {
            // One connection per user.
            entity.HasIndex(c => c.UserId).IsUnique();

            entity.HasOne(c => c.User)
                .WithMany()
                .HasForeignKey(c => c.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ExternalGym>(entity =>
        {
            // Global, shared across users: one row per real gym on a source. Not user-scoped, so no
            // per-user query filter applies here.
            entity.HasIndex(g => new { g.Source, g.ExternalId }).IsUnique();
        });

        modelBuilder.Entity<GymGradePoint>(entity =>
        {
            // Part of the gym's (shared) calibration; deleting the gym takes its points with it.
            entity.HasOne(p => p.ExternalGym)
                .WithMany()
                .HasForeignKey(p => p.ExternalGymId)
                .OnDelete(DeleteBehavior.Cascade);

            // At most one base-points entry per (gym, grade).
            entity.HasIndex(p => new { p.ExternalGymId, p.Grade }).IsUnique();
        });

        modelBuilder.Entity<ExternalAscent>(entity =>
        {
            // One row per (user, source, source-id): the upsert key across re-syncs.
            entity.HasIndex(a => new { a.UserId, a.Source, a.ExternalId }).IsUnique();
            entity.HasIndex(a => new { a.UserId, a.LoggedAt });

            entity.HasOne(a => a.User)
                .WithMany()
                .HasForeignKey(a => a.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // The gym is global; removing it detaches the ascent rather than deleting logged history.
            entity.HasOne(a => a.ExternalGym)
                .WithMany()
                .HasForeignKey(a => a.ExternalGymId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(a => a.Activity)
                .WithMany()
                .HasForeignKey(a => a.ActivityId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<DeletedExternalAscent>(entity =>
        {
            entity.HasKey(a => new { a.UserId, a.Source, a.ExternalId });
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(a => a.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<UserGradeMapping>(entity =>
        {
            // One resolution per (user, raw grade token).
            entity.HasIndex(m => new { m.UserId, m.RawGradeKey }).IsUnique();

            entity.HasOne(m => m.User)
                .WithMany()
                .HasForeignKey(m => m.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // An imported activity references a gym instead of a wall. The gym is global; removing it
        // nulls the field rather than blocking the delete (mirrors the Activity → Wall SetNull).
        modelBuilder.Entity<Activity>(entity =>
        {
            entity.HasOne(a => a.ExternalGym)
                .WithMany()
                .HasForeignKey(a => a.ExternalGymId)
                .OnDelete(DeleteBehavior.SetNull);
        });
    }

    private static void ConfigureWallPanel(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WallPanel>(entity =>
        {
            // Panels are part of the wall aggregate; deleting the wall takes its panels with it.
            entity.HasOne(p => p.Wall)
                .WithMany(w => w.Panels)
                .HasForeignKey(p => p.WallId)
                .OnDelete(DeleteBehavior.Cascade);

            // At most one panel per grid slot per generation.
            entity.HasIndex(p => new { p.WallId, p.Col, p.Row, p.Generation }).IsUnique();
        });

        // A hold points at its panel optionally; removing a panel detaches the holds
        // (SetNull) rather than deleting them, so boulders survive a panel change.
        modelBuilder.Entity<Hold>(entity =>
        {
            entity.HasOne(h => h.WallPanel)
                .WithMany()
                .HasForeignKey(h => h.WallPanelId)
                .OnDelete(DeleteBehavior.SetNull);
        });
    }

    private static void ConfigureHoldLink(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<HoldLink>(entity =>
        {
            // Links belong to the wall aggregate; the wall delete cascades them away.
            entity.HasOne(l => l.Wall)
                .WithMany()
                .HasForeignKey(l => l.WallId)
                .OnDelete(DeleteBehavior.Cascade);

            // Restrict + WithMany() on both hold ends: the wall cascade already covers cleanup,
            // and two cascade paths from the same holds would be rejected on Postgres.
            entity.HasOne(l => l.HoldA)
                .WithMany()
                .HasForeignKey(l => l.HoldAId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(l => l.HoldB)
                .WithMany()
                .HasForeignKey(l => l.HoldBId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(l => l.WallId);
            entity.HasIndex(l => new { l.HoldAId, l.HoldBId }).IsUnique();
        });
    }

    private static void ConfigureBoulderHoldMove(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BoulderHoldMove>(entity =>
        {
            entity.HasOne(m => m.Boulder).WithMany().HasForeignKey(m => m.BoulderId).OnDelete(DeleteBehavior.Cascade);

            // A deleted hold must not take the record of the move with it: the row stays, the end is nulled.
            entity.HasOne(m => m.OldHold).WithMany().HasForeignKey(m => m.OldHoldId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(m => m.NewHold).WithMany().HasForeignKey(m => m.NewHoldId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(m => m.BoulderId);
            entity.HasIndex(m => m.WallId);
        });
    }

    private static void ConfigureHoldGenerationLink(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<HoldGenerationLink>(entity =>
        {
            // Lineage belongs to the wall aggregate; the wall delete cascades it away.
            entity.HasOne(l => l.Wall)
                .WithMany()
                .HasForeignKey(l => l.WallId)
                .OnDelete(DeleteBehavior.Cascade);

            // Restrict + WithMany() on both hold ends: the wall cascade already covers cleanup,
            // and two cascade paths from the same holds would be rejected on Postgres.
            entity.HasOne(l => l.OldHold)
                .WithMany()
                .HasForeignKey(l => l.OldHoldId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(l => l.NewHold)
                .WithMany()
                .HasForeignKey(l => l.NewHoldId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(l => l.WallId);

            // Filtered: both ends are nullable now (a deleted hold tombstones its end rather than
            // destroying the lineage row), and Postgres treats NULLs as DISTINCT, so an unfiltered
            // unique index would silently stop constraining anything the moment an end goes NULL.
            // Uniqueness is what we actually want for LIVE pairs, so state exactly that.
            entity.HasIndex(l => new { l.OldHoldId, l.NewHoldId })
                .IsUnique()
                .HasFilter("\"OldHoldId\" IS NOT NULL AND \"NewHoldId\" IS NOT NULL");
            entity.HasIndex(l => new { l.WallId, l.ToGeneration });
        });
    }

    private static void ConfigureApiKey(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ApiKey>(entity =>
        {
            // Validation is a hash lookup on every machine request, so it has to be an index hit.
            entity.HasIndex(k => k.KeyHash).IsUnique();

            // Defaulted in the database as well as on the entity, so the migration backfills every
            // key that existed before the column did — those tablets were governed by the wall flag
            // alone, and must keep being governed by it alone.
            entity.Property(k => k.AllowAnonymousKioskSetting).HasDefaultValue(true);

            entity.HasOne(k => k.User)
                .WithMany()
                .HasForeignKey(k => k.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // A deleted wall takes its wall-scoped keys with it; they can address nothing else.
            entity.HasOne(k => k.Wall)
                .WithMany()
                .HasForeignKey(k => k.WallId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigureWallTemperatureReading(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WallTemperatureReading>(entity =>
        {
            entity.HasOne(r => r.Wall)
                .WithMany()
                .HasForeignKey(r => r.WallId)
                .OnDelete(DeleteBehavior.Cascade);

            // Every read is "this wall, this time range".
            entity.HasIndex(r => new { r.WallId, r.RecordedAt });
        });
    }

    private static void ConfigureWallImage(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WallImage>(entity =>
        {
            entity.HasOne(i => i.Wall)
                .WithMany()
                .HasForeignKey(i => i.WallId)
                .OnDelete(DeleteBehavior.Cascade);

            // The gallery query is always "this wall, newest capture first".
            entity.HasIndex(i => new { i.WallId, i.CapturedAt });
        });
    }

    private static void ConfigureActivity(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Activity>(entity =>
        {
            entity.HasIndex(a => new { a.UserId, a.StartedAt });

            // A tracked save never lands over a change it did not see (see ActivityRevision).
            entity.Property(a => a.Revision).IsConcurrencyToken();
            entity.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Activities_Effort", "\"Effort\" BETWEEN 1 AND 10");
                t.HasCheckConstraint("CK_Activities_SessionRating", "\"SessionRating\" BETWEEN 1 AND 5");
                t.HasCheckConstraint("CK_Activities_HealthTimes", "(\"HealthStart\" IS NULL) = (\"HealthEnd\" IS NULL)");
            });

            entity.HasOne(a => a.User)
                .WithMany()
                .HasForeignKey(a => a.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            // A wall can be deleted while its activities remain (training-only after that).
            entity.HasOne(a => a.Wall)
                .WithMany()
                .HasForeignKey(a => a.WallId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        // The event → activity links are all optional; deleting an activity detaches its events
        // (SetNull) rather than deleting the logged history. Indexed for the per-activity lookups.
        modelBuilder.Entity<Attempt>(entity =>
        {
            entity.HasOne(a => a.Activity)
                .WithMany()
                .HasForeignKey(a => a.ActivityId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(a => a.ActivityId);
        });

        modelBuilder.Entity<HangboardSession>(entity =>
        {
            entity.HasOne(h => h.Activity)
                .WithMany()
                .HasForeignKey(h => h.ActivityId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(h => h.ActivityId);
        });

        modelBuilder.Entity<PullupSession>(entity =>
        {
            entity.HasOne(p => p.Activity)
                .WithMany()
                .HasForeignKey(p => p.ActivityId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(p => p.ActivityId);
        });
    }

    private static void ConfigureUser(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(u => u.Identifier).IsUnique();

            // Password-login username is unique across users. Filtered to non-null so the many users
            // without a password login (all NULLs) don't collide. Postgres ignores NULLs in a unique
            // index anyway, but the explicit filter keeps the intent and the SQL identical everywhere.
            entity.HasIndex(u => u.LoginUsername)
                .IsUnique()
                .HasFilter("\"LoginUsername\" IS NOT NULL");

            // Email is unique across users. Filtered to non-null so the many users without one (all
            // NULLs) don't collide. Case-insensitive uniqueness comes from always storing the address
            // normalized (lower-cased), the same way LoginUsername is — same index shape.
            entity.HasIndex(u => u.Email)
                .IsUnique()
                .HasFilter("\"Email\" IS NOT NULL");

            // Home wall is an optional scalar FK (no nav) so it never trips the Wall membership
            // query filter. Deleting the wall nulls the field rather than blocking the delete.
            entity.HasOne<Wall>()
                .WithMany()
                .HasForeignKey(u => u.HomeWallId)
                .OnDelete(DeleteBehavior.SetNull);

            // A gym may be home instead of a wall, never both.
            entity.HasOne<Gym>()
                .WithMany()
                .HasForeignKey(u => u.HomeGymId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.ToTable(t => t.HasCheckConstraint("CK_Users_OneHome", "NOT (\"HomeWallId\" IS NOT NULL AND \"HomeGymId\" IS NOT NULL)"));

            // The Ghost system row. Seeded through the MODEL rather than by startup code so it
            // arrives with the migration in production AND with EnsureCreated in tests: every
            // Boulder.CreatedByUserId is a required, restrict-deleted FK, so a boulder set at an
            // unattended kiosk has nothing to point at if this row can ever be missing.
            entity.HasData(GhostUser.Create());
        });
    }

    private static void ConfigureUserIdentity(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UserIdentity>(entity =>
        {
            // A provider identity is part of the user aggregate; deleting the user takes its linked
            // provider identities with it.
            entity.HasOne(i => i.User)
                .WithMany(u => u.Identities)
                .HasForeignKey(i => i.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // A given provider subject maps to exactly one local user.
            entity.HasIndex(i => new { i.Provider, i.ProviderUserId }).IsUnique();

            entity.HasIndex(i => i.UserId);
        });
    }

    private static void ConfigurePushSubscription(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PushSubscription>(entity =>
        {
            // A push subscription belongs to the user aggregate; deleting the user takes their
            // subscriptions with it.
            entity.HasOne(s => s.User)
                .WithMany(u => u.PushSubscriptions)
                .HasForeignKey(s => s.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // Delivery + upsert key: one row per push endpoint.
            entity.HasIndex(s => s.Endpoint).IsUnique();

            // Recipient fan-out loads "all subscriptions for these user ids".
            entity.HasIndex(s => s.UserId);
        });
    }

    private static void ConfigureEmailVerificationCode(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<EmailVerificationCode>(entity =>
        {
            // Every lookup (rate-limit check, invalidate-priors, verify) is keyed by (email, purpose).
            entity.HasIndex(c => new { c.Email, c.Purpose });
        });
    }

    /// <summary>
    /// Change tracking for the JSON-converted shape-point lists (<see cref="Hold.ShapePoints"/>,
    /// <see cref="Wall.BorderPoints"/>, <see cref="WallSegment.Points"/>). Without a comparer EF
    /// cannot tell whether a converted collection changed and rewrites the column on every
    /// SaveChanges — real write amplification on a table with thousands of holds. Compares by
    /// value, hashes by value, and snapshots by deep copy so the original is preserved for the
    /// comparison rather than aliasing the list the caller is about to mutate in place.
    /// </summary>
    private static readonly ValueComparer<List<ShapePoint>> ShapePointsComparer = new(
        (left, right) => left == null
            ? right == null
            : right != null && left.Count == right.Count
                && left.Zip(right).All(pair => pair.First.Dx == pair.Second.Dx && pair.First.Dy == pair.Second.Dy),
        points => points.Aggregate(
            0,
            (hash, point) => HashCode.Combine(hash, point.Dx, point.Dy)),
        points => points.Select(point => new ShapePoint { Dx = point.Dx, Dy = point.Dy }).ToList());

    private static readonly ValueComparer<List<string>?> NullableStringsComparer = new(
        (left, right) => left == null ? right == null : right != null && left.SequenceEqual(right),
        values => values == null ? 0 : values.Aggregate(0, (hash, value) => HashCode.Combine(hash, value)),
        values => values == null ? null : values.ToList());

    /// <summary>The same comparer for the properties whose list is itself nullable.</summary>
    private static readonly ValueComparer<List<ShapePoint>?> NullableShapePointsComparer = new(
        (left, right) => left == null
            ? right == null
            : right != null && left.Count == right.Count
                && left.Zip(right).All(pair => pair.First.Dx == pair.Second.Dx && pair.First.Dy == pair.Second.Dy),
        points => points == null
            ? 0
            : points.Aggregate(0, (hash, point) => HashCode.Combine(hash, point.Dx, point.Dy)),
        points => points == null
            ? null
            : points.Select(point => new ShapePoint { Dx = point.Dx, Dy = point.Dy }).ToList());

    /// <summary>The same value semantics for a nullable list of rings (<see cref="Hold.ShapeHoles"/>).</summary>
    private static readonly ValueComparer<List<List<ShapePoint>>?> NullableShapeRingsComparer = new(
        (left, right) => left == null
            ? right == null
            : right != null && left.Count == right.Count
                && left.Zip(right).All(ring => ring.First.Count == ring.Second.Count
                    && ring.First.Zip(ring.Second).All(pair => pair.First.Dx == pair.Second.Dx && pair.First.Dy == pair.Second.Dy)),
        rings => rings == null
            ? 0
            : rings.Aggregate(0, (hash, ring) => ring.Aggregate(hash, (h, point) => HashCode.Combine(h, point.Dx, point.Dy))),
        rings => ShapePoint.CloneRings(rings));

    private void ConfigureWall(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Wall>(entity =>
        {
            entity.HasOne(w => w.Owner)
                .WithMany()
                .HasForeignKey(w => w.OwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(w => w.ShareToken)
                .IsUnique()
                .HasFilter("\"ShareToken\" IS NOT NULL");

            entity.HasIndex(w => w.JoinToken)
                .IsUnique()
                .HasFilter("\"JoinToken\" IS NOT NULL");

            // One demo per wall: a second create racing the first fails here even across processes.
            entity.HasIndex(w => w.DemoSourceWallId)
                .IsUnique()
                .HasFilter("\"DemoSourceWallId\" IS NOT NULL");

            entity.Property(w => w.BorderPoints)
                .HasConversion(
                    v => v == null ? null : JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                    v => v == null ? null : JsonSerializer.Deserialize<List<ShapePoint>>(v, (JsonSerializerOptions?)null),
                    NullableShapePointsComparer);

            entity.ToTable(t =>
            {
                t.HasCheckConstraint(SectionHasGymConstraint, "\"Kind\" = 0 OR \"GymId\" IS NOT NULL");
                t.HasCheckConstraint(SectionInUpdateModeConstraint, "\"Kind\" = 0 OR (\"UnderMaintenance\" AND \"MaintenanceByUserId\" IS NULL)");
            });

            // Independent gates, ANDed. The first is the ordinary membership gate and is
            // unchanged (Guid.Empty still disables it for anonymous/share-token reads). The second
            // is the kiosk gate: a tablet is registered to exactly ONE wall, so a kiosk session sees
            // that wall and nothing else — including anonymous kiosk browsing, where the membership
            // gate is open. null means "not a kiosk" and leaves the filter as it always was.
            entity.HasQueryFilter(w =>
                (PublicOnly || CurrentUserId == Guid.Empty || w.Id == OpenSectionId
                    || w.Members.Any(m => m.UserId == CurrentUserId)

                    // A gym's admins and moderators are those of its walls, with no member row of their own.
                    || (w.GymId != null && GymMembers.Any(m => m.GymId == w.GymId && m.UserId == CurrentUserId)))
                && (KioskWallId == null || w.Id == KioskWallId)

                // A gym's section is no wall: left out for everybody and with no user too, but for the one this context
                // was opened for (GymClimberAccess).
                && (w.Kind == WallKind.Board || w.Id == OpenSectionId)

                // The third gate, fail closed: a context stamped PublicOnly reads public walls and nothing else,
                // whoever the current user is, so a read that forgot its own predicate still shows no private wall.
                // A public wall in update mode is closed to them too, as it is to its members. A gym's wall is public
                // without the flag, unless the gym is hidden.
                && (!PublicOnly || ((w.IsPublic || (w.Gym != null && !w.Gym.IsHidden)) && !w.UnderMaintenance && !PublicClosed)));
        });
    }

    private static void ConfigureWallMember(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WallMember>(entity =>
        {
            entity.HasKey(wm => new { wm.UserId, wm.WallId });

            entity.HasOne(wm => wm.User)
                .WithMany(u => u.WallMemberships)
                .HasForeignKey(wm => wm.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(wm => wm.Wall)
                .WithMany(w => w.Members)
                .HasForeignKey(wm => wm.WallId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigureWallSegment(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WallSegment>(entity =>
        {
            entity.HasOne(s => s.Wall)
                .WithMany(w => w.Segments)
                .HasForeignKey(s => s.WallId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(s => new { s.WallId, s.SortOrder });

            entity.Property(s => s.Points)
                .HasConversion(
                    v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                    v => JsonSerializer.Deserialize<List<ShapePoint>>(v, (JsonSerializerOptions?)null) ?? new List<ShapePoint>(),
                    ShapePointsComparer);
        });
    }

    private static void ConfigureHold(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Hold>(entity =>
        {
            // A tracked save never lands over a change it did not see (see HoldRevision).
            entity.Property(h => h.Revision).IsConcurrencyToken();
            entity.HasOne(h => h.Wall)
                .WithMany(w => w.Holds)
                .HasForeignKey(h => h.WallId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(h => new { h.WallId, h.Generation });

            entity.Property(h => h.ShapePoints)
                .HasConversion(
                    v => v == null ? null : JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                    v => v == null ? null : JsonSerializer.Deserialize<List<ShapePoint>>(v, (JsonSerializerOptions?)null),
                    NullableShapePointsComparer);

            entity.Property(h => h.ShapeControlPoints)
                .HasConversion(
                    v => v == null ? null : JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                    v => v == null ? null : JsonSerializer.Deserialize<List<ShapePoint>>(v, (JsonSerializerOptions?)null),
                    NullableShapePointsComparer);

            // Same JSON column convention as ShapePoints: a list of rings, each ring a ShapePoint list.
            entity.Property(h => h.ShapeHoles)
                .HasConversion(
                    v => v == null ? null : JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                    v => v == null ? null : JsonSerializer.Deserialize<List<List<ShapePoint>>>(v, (JsonSerializerOptions?)null),
                    NullableShapeRingsComparer);
        });
    }

    private static void ConfigureBoulder(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Boulder>(entity =>
        {
            // The single hold type of 0.7.x, kept as a shadow column for one release so a rollback to 0.7.1 still reads it;
            // HoldTypes replaces it (migration BoulderHoldTypesSet). A later release drops it.
            entity.Property<int?>("DominantHoldType");

            entity.Property(b => b.LapGrades)
                .HasConversion(
                    v => v == null ? null : JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                    v => v == null ? null : JsonSerializer.Deserialize<List<string>>(v, (JsonSerializerOptions?)null),
                    NullableStringsComparer);

            entity.HasOne(b => b.Wall)
                .WithMany(w => w.Boulders)
                .HasForeignKey(b => b.WallId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(b => b.CreatedBy)
                .WithMany()
                .HasForeignKey(b => b.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<Boulder>()
                .WithMany()
                .HasForeignKey(b => b.ParentBoulderId)
                .OnDelete(DeleteBehavior.SetNull);
        });
    }

    private static void ConfigureBoulderHold(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BoulderHold>(entity =>
        {
            entity.HasKey(bh => new { bh.BoulderId, bh.HoldId });

            entity.HasOne(bh => bh.Boulder)
                .WithMany(b => b.BoulderHolds)
                .HasForeignKey(bh => bh.BoulderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(bh => bh.Hold)
                .WithMany(h => h.BoulderHolds)
                .HasForeignKey(bh => bh.HoldId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureAttempt(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Attempt>(entity =>
        {
            entity.HasOne(a => a.Boulder)
                .WithMany(b => b.Attempts)
                .HasForeignKey(a => a.BoulderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(a => a.User)
                .WithMany(u => u.Attempts)
                .HasForeignKey(a => a.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            // Offline replay: the same queued attempt may arrive twice. Scoped to the user, so an id another
            // person happened to send is never their replay, and never blocks their insert.
            // The plain user index stays: the replay index is partial, so it cannot serve a lookup by user.
            entity.HasIndex(a => a.UserId);
            entity.HasIndex(a => new { a.UserId, a.ClientRequestId })
                .IsUnique()
                .HasFilter("\"ClientRequestId\" IS NOT NULL");
        });
    }

    private static void ConfigureWallReset(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WallReset>(entity =>
        {
            entity.HasIndex(wr => new { wr.WallId, wr.Generation }).IsUnique();

            entity.HasOne(wr => wr.Wall)
                .WithMany(w => w.Resets)
                .HasForeignKey(wr => wr.WallId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(wr => wr.ResetBy)
                .WithMany()
                .HasForeignKey(wr => wr.ResetByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureActivityLog(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ActivityLogEntry>(entity =>
        {
            entity.HasOne(a => a.Wall)
                .WithMany()
                .HasForeignKey(a => a.WallId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(a => a.Boulder)
                .WithMany()
                .HasForeignKey(a => a.BoulderId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(a => a.User)
                .WithMany()
                .HasForeignKey(a => a.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(a => a.SubjectUser)
                .WithMany()
                .HasForeignKey(a => a.SubjectUserId)
                .OnDelete(DeleteBehavior.SetNull);

            // An attempt's entry goes with the attempt, whichever way it is deleted (a boulder's attempts cascade too).
            entity.HasOne(a => a.Attempt)
                .WithMany()
                .HasForeignKey(a => a.AttemptId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(a => new { a.WallId, a.Timestamp });
            entity.HasIndex(a => new { a.BoulderId, a.Timestamp });
            entity.HasIndex(a => a.AttemptId);
        });
    }

    private static void ConfigureGradeProposal(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<GradeProposal>(entity =>
        {
            entity.HasOne(gp => gp.Boulder)
                .WithMany(b => b.GradeProposals)
                .HasForeignKey(gp => gp.BoulderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(gp => gp.ProposedBy)
                .WithMany()
                .HasForeignKey(gp => gp.ProposedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            // One open proposal per boulder: a second propose updates it (ProposeGradeAsync), and the index makes two
            // concurrent first proposals collide instead of leaving two open ones.
            // The plain index stays too: it serves every lookup and the cascade from the boulder, resolved rows included.
            entity.HasIndex(gp => gp.BoulderId, "IX_GradeProposals_BoulderId");
            entity.HasIndex(gp => gp.BoulderId, "IX_GradeProposals_BoulderId_Open")
                .IsUnique()
                .HasFilter("NOT \"IsResolved\"");
        });
    }

    private static void ConfigureBoulderRating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BoulderRating>(entity =>
        {
            entity.HasKey(r => new { r.BoulderId, r.UserId });

            entity.HasOne(r => r.Boulder)
                .WithMany(b => b.Ratings)
                .HasForeignKey(r => r.BoulderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(r => r.User)
                .WithMany()
                .HasForeignKey(r => r.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureBoulderFavorite(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BoulderFavorite>(entity =>
        {
            entity.HasKey(f => new { f.BoulderId, f.UserId });

            entity.HasOne(f => f.Boulder)
                .WithMany(b => b.Favorites)
                .HasForeignKey(f => f.BoulderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(f => f.User)
                .WithMany()
                .HasForeignKey(f => f.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureBoulderProject(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BoulderProject>(entity =>
        {
            entity.HasKey(p => new { p.BoulderId, p.UserId });

            entity.HasOne(p => p.Boulder)
                .WithMany(b => b.Projects)
                .HasForeignKey(p => p.BoulderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(p => p.User)
                .WithMany()
                .HasForeignKey(p => p.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureBoulderSetter(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BoulderSetter>(entity =>
        {
            entity.HasKey(s => new { s.BoulderId, s.UserId });

            entity.HasOne(s => s.Boulder)
                .WithMany(b => b.Setters)
                .HasForeignKey(s => s.BoulderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(s => s.User)
                .WithMany()
                .HasForeignKey(s => s.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureBoulderComment(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BoulderComment>(entity =>
        {
            entity.HasOne(c => c.Boulder)
                .WithMany(b => b.Comments)
                .HasForeignKey(c => c.BoulderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(c => c.User)
                .WithMany()
                .HasForeignKey(c => c.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            // Offline replay: a comment has no natural dedupe key. Scoped to the user, like attempts.
            entity.HasIndex(c => c.UserId);
            entity.HasIndex(c => new { c.UserId, c.ClientRequestId })
                .IsUnique()
                .HasFilter("\"ClientRequestId\" IS NOT NULL");
        });
    }

    private static void ConfigureBetaVideo(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BetaVideo>(entity =>
        {
            entity.HasOne(v => v.Boulder)
                .WithMany(b => b.BetaVideos)
                .HasForeignKey(v => v.BoulderId)
                .OnDelete(DeleteBehavior.Cascade);

            // Deleting a user must not silently take their beta with it — same stance as comments.
            entity.HasOne(v => v.UploadedBy)
                .WithMany()
                .HasForeignKey(v => v.UploadedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            // The carousel query is always "this boulder, newest first".
            entity.HasIndex(v => new { v.BoulderId, v.CreatedAt });

            // The normalizer's hot query is "the oldest clip still waiting to be encoded", so the
            // status column is indexed to keep that a cheap lookup even with a large backlog.
            entity.HasIndex(v => v.EncodingStatus);
        });
    }
}
