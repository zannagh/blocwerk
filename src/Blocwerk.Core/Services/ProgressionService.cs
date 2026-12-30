using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public interface IProgressionService
{
    Task<UserProgression> GetProgressionAsync();

    /// <summary>
    /// Progression for another member, using an explicit window and grouping. The current viewer must
    /// share at least one wall with <paramref name="userId"/>; otherwise an empty progression is
    /// returned (defence-in-depth — the page also gates this). Passing the viewer's own id is allowed.
    /// </summary>
    Task<UserProgression> GetProgressionForUserAsync(Guid userId, int windowDays, ProgressionGroupBy groupBy);

    Task<List<DayActivity>> GetActivityGridAsync(int weeks = 20);

    /// <summary>
    /// The GitHub-style day grid for a single calendar <paramref name="year"/>: Jan 1 → Dec 31 padded out
    /// to whole Sunday-started weeks (so the first/last columns spill a few days into the neighbouring
    /// years, matching a contribution graph). Same per-day intensity bucketing as <see cref="GetActivityGridAsync"/>.
    /// </summary>
    Task<List<DayActivity>> GetActivityGridForYearAsync(int year);

    /// <summary>
    /// The calendar years that have any activity to show: from the earliest year with data through the
    /// current year (a contiguous run). Always returns at least the current year, so the caller can render
    /// an empty grid and omit the year selector when only one year is present.
    /// </summary>
    Task<List<int>> GetActivityYearsAsync();

    Task<DaySummary> GetDaySummaryAsync(DateOnly date);

    Task UpdateProgressionWindowAsync(int days);

    Task UpdateProgressionGroupingAsync(ProgressionGroupBy groupBy);

    /// <summary>Activities (gap-clustered sessions) within the user's progression window, newest first.</summary>
    Task<List<ActivitySummary>> GetActivitiesAsync();

    Task<ActivityDetail?> GetActivityAsync(Guid activityId);

    Task UpdateActivityDurationAsync(Guid activityId, int minutes);

    /// <summary>
    /// Sets (1 to 10) or clears (null) how hard one of the caller's own activities felt. Throws
    /// <see cref="InvalidOperationException"/> for an unknown activity or someone else's, and
    /// <see cref="ArgumentOutOfRangeException"/> outside the scale.
    /// </summary>
    Task UpdateActivityEffortAsync(Guid activityId, int? effort);

    /// <summary>Sets how good an activity of the caller's was (1 to 5), or clears it.</summary>
    Task UpdateActivityRatingAsync(Guid activityId, int? rating);

    /// <summary>
    /// Leaderboard for every member of <paramref name="wallId"/>: their hardest send (all-time, this
    /// wall), their wall-scoped rolling boulder score, and their all-time training volume on the wall.
    /// Members with no data appear with a null grade and zero score/volume. Ordered by score descending.
    /// </summary>
    Task<IReadOnlyList<WallLeaderboardEntry>> GetWallLeaderboardAsync(Guid wallId);

    /// <summary>
    /// The demo wall's leaderboard for any reader, share link included: its made-up climbers, as the members' board is
    /// scored. Empty for any wall that is not the demo.
    /// </summary>
    Task<IReadOnlyList<WallLeaderboardEntry>> GetDemoLeaderboardAsync(Guid wallId, CancellationToken ct);
}

public record UserProgression(
    double BoulderScore,
    string? BoulderGrade,
    double TrainingScore,
    int WindowDays,
    ProgressionGroupBy GroupBy,
    List<ProgressionBucket> Buckets);

/// <summary>
/// One group-by bucket (a day, ISO week, or calendar month). Boulder/Training scores are null when
/// the bucket has no qualifying activity (rendered as a gap); Volume is always present (0 = no activity).
/// </summary>
public record ProgressionBucket(
    DateOnly Start,
    DateOnly End,
    string Label,
    double? BoulderScore,
    string? BoulderGrade,
    double? TrainingScore,
    double VolumeMinutes);

public record DayActivity(DateOnly Date, int Intensity);

public record DaySummary(
    DateOnly Date,
    List<BoulderAttemptSummary> Boulders,
    List<HangboardSession> Hangboard,
    List<PullupSession> Pullups,
    TimeSpan? SessionDuration);

/// <summary>One boulder somebody climbed on, with their best result there.</summary>
/// <param name="BoulderName">The boulder.</param>
/// <param name="Grade">The grade the best result counts at.</param>
/// <param name="BestResult">The best result.</param>
/// <param name="AttemptCount">All entries on the boulder.</param>
/// <param name="Laps">The finished laps of the best result on a circuit, when stated.</param>
public record BoulderAttemptSummary(string BoulderName, string? Grade, AttemptType BestResult, int AttemptCount, int? Laps = null)
{
    /// <summary>
    /// "Level" and what a gym with grades of its own calls this boulder's, for a reader who sees levels; else null. For the web:
    /// the app's answer keeps <see cref="Grade"/>.
    /// </summary>
    public string? Level { get; init; }
}

public record ActivitySummary(
    Guid Id,
    DateOnly Date,
    DateTimeOffset StartedAt,
    int DurationMinutes,
    int BoulderCount,
    int HangboardCount,
    int PullupCount,
    string? WallName,
    string? GymName,
    int? Effort = null,
    ActivityEffortSource? EffortSource = null,
    int? SessionRating = null);

public record ActivityDetail(
    Guid Id,
    DateOnly Date,
    DateTimeOffset StartedAt,
    int DurationMinutes,
    bool DurationIsManual,
    List<BoulderAttemptSummary> Boulders,
    List<HangboardSession> Hangboard,
    List<PullupSession> Pullups,
    string? WallName,
    string? GymName,
    int? Effort = null,
    ActivityEffortSource? EffortSource = null,
    ActivityTimeSource TimeSource = ActivityTimeSource.Events,
    int? SessionRating = null,
    bool HasStartTime = true,
    TimeOnly? PickedStart = null,
    IReadOnlyList<ActivitySession>? Sessions = null)
{
    /// <summary>
    /// Whether "Tick climbs" fits this activity: it has nothing but a length, typed or from Apple Health. Not one with a
    /// climb (on a boulder, by grade or imported), nor a hangboard or pull-up workout, whose day a joined session would lock.
    /// </summary>
    public bool OffersTickClimbs => DurationMinutes > 0 && Boulders.Count == 0 && Hangboard.Count == 0 && Pullups.Count == 0;
}

/// <summary>A climber's progress, their activities and the boards, read from what they logged.</summary>
public partial class ProgressionService : IProgressionService
{
    private readonly IDbContextFactory<BlocwerkDbContext> _dbContextFactory;
    private readonly ICurrentUserService _currentUserService;
    private readonly IWallService _wallService;
    private readonly ILogger<ProgressionService> _logger;
    private readonly IKioskContext? _kiosk;

    public ProgressionService(IDbContextFactory<BlocwerkDbContext> dbContextFactory, ICurrentUserService currentUserService, IWallService wallService, ILogger<ProgressionService> logger, IKioskContext? kiosk = null)
    {
        _kiosk = kiosk;
        _dbContextFactory = dbContextFactory;
        _currentUserService = currentUserService;
        _wallService = wallService;
        _logger = logger;
    }

    /// <summary>Days a send counts toward the boulder rating before it decays out (TopLogger-style).</summary>
    private const int RatingWindowDays = 60;

    public async Task<UserProgression> GetProgressionAsync()
    {
        var user = await _currentUserService.GetCurrentUserAsync();
        return await ComputeProgressionAsync(user.Id, user.ProgressionWindowDays, user.ProgressionGroupBy, ActivityDuration.Minutes, PersonDay.Zone(user.TimeZoneId));
    }

    public async Task<UserProgression> GetProgressionForUserAsync(Guid userId, int windowDays, ProgressionGroupBy groupBy)
    {
        var viewer = await _currentUserService.GetCurrentUserAsync();

        // Defence-in-depth: only surface another member's progression when the viewer shares a wall
        // with them. Viewing one's own progression is always allowed.
        if (viewer.Id != userId && !await _wallService.UsersShareAWallAsync(viewer.Id, userId))
        {
            _logger.LogWarning("User {ViewerId} denied progression for {TargetId} (no shared wall)", viewer.Id, userId);
            return new UserProgression(0, null, 0, windowDays, groupBy, []);
        }

        Func<Activity, int> length = viewer.Id == userId ? ActivityDuration.Minutes : ActivityDuration.SharedMinutes;

        // Only the person sees anything of their time zone: for everybody else the days are UTC days.
        var zone = viewer.Id == userId ? PersonDay.Zone(viewer.TimeZoneId) : TimeZoneInfo.Utc;
        return await ComputeProgressionAsync(userId, Math.Clamp(windowDays, 7, 365), groupBy, length, zone);
    }

    private async Task<UserProgression> ComputeProgressionAsync(
        Guid userId, int windowDays, ProgressionGroupBy groupBy, Func<Activity, int> length, TimeZoneInfo zone)
    {
        using var op = BlocwerkMetrics.TimeOperation("Progression.Get");
        try
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync();

            var now = DateTimeOffset.UtcNow;
            var cutoff = now.AddDays(-windowDays);

            // Boulder rating is a rolling window: a send counts for RatingWindowDays, then decays out
            // (TopLogger-style). So the curve needs attempts from one rating-window BEFORE the view
            // starts, for the earliest bucket's trailing window.
            var attempts = await db.Attempts
                .Include(a => a.Boulder)
                .Where(a => a.UserId == userId && a.Timestamp >= cutoff.AddDays(-RatingWindowDays))
                .ToListAsync();

            // Imported ascents (TopLogger etc.) feed the rating alongside native attempts. The mapped
            // grade lives on the ascent itself, so no Include is needed. Same trailing window as above.
            var ascents = await db.ExternalAscents
                .Where(a => a.UserId == userId && a.LoggedAt >= cutoff.AddDays(-RatingWindowDays))
                .ToListAsync();

            // Current rating = the rolling score as of now, independent of the view window.
            var ratingAttempts = attempts.Where(a => a.Timestamp >= now.AddDays(-RatingWindowDays)).ToList();
            var ratingAscents = ascents.Where(a => a.LoggedAt >= now.AddDays(-RatingWindowDays)).ToList();

            // Climbs logged by grade in a gym are the third source, with the same trailing window.
            var gymAscents = await db.GymAscents
                .Where(a => a.UserId == userId && a.LoggedAt >= cutoff.AddDays(-RatingWindowDays))
                .ToListAsync();
            var ratingGym = GymAscentStats.SendScores(gymAscents.Where(a => a.LoggedAt >= now.AddDays(-RatingWindowDays)));
            var disputes = await GradeDisputes.LoadAsync(db, attempts);
            var boulderScore = CalculateBoulderScore(ratingAttempts, disputes, ratingAscents, ratingGym);
            var boulderGrade = GradeScoring.ScoreToGrade(boulderScore);

            var hangboard = await db.HangboardSessions
                .Where(h => h.UserId == userId && h.Timestamp >= cutoff)
                .ToListAsync();
            var pullups = await db.PullupSessions
                .Where(p => p.UserId == userId && p.Timestamp >= cutoff)
                .ToListAsync();
            var trainingScore = CalculateTrainingScore(hangboard, pullups);

            var activities = await db.Activities
                .Where(a => a.UserId == userId && a.StartedAt >= cutoff)
                .ToListAsync();

            // Boulder is a rolling rating per bucket (smooth, continuous); training and volume are
            // per-period sums. Reuses the rows already loaded above.
            var days = await ActivityDays.LoadAsync(db, activities.Select(a => a.Id).ToList(), zone);
            var volume = activities.Select(a => (days.Of(a), length(a))).ToList();
            var buckets = BuildBuckets(groupBy, cutoff, attempts, disputes, ascents, gymAscents, hangboard, pullups, volume, zone);

            return new UserProgression(boulderScore, boulderGrade, trainingScore, windowDays, groupBy, buckets);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<List<DayActivity>> GetActivityGridAsync(int weeks = 20)
    {
        var days = weeks * 7;
        var endDate = PersonDay.Of(DateTimeOffset.UtcNow, PersonDay.Zone((await _currentUserService.GetCurrentUserAsync()).TimeZoneId));
        var startDate = endDate.AddDays(-days);
        return await ComputeActivityGridAsync(startDate, endDate, "Progression.GetActivityGrid");
    }

    public async Task<List<DayActivity>> GetActivityGridForYearAsync(int year)
    {
        var jan1 = new DateOnly(year, 1, 1);
        var dec31 = new DateOnly(year, 12, 31);

        // GitHub-style: columns are Sunday-started weeks, so pad the range back to the Sunday on/before
        // Jan 1 and forward to the Saturday on/after Dec 31. The grid is then a whole number of weeks.
        var startDate = jan1.AddDays(-(int)jan1.DayOfWeek);
        var endDate = dec31.AddDays(6 - (int)dec31.DayOfWeek);
        return await ComputeActivityGridAsync(startDate, endDate, "Progression.GetActivityGridForYear");
    }

    public async Task<List<int>> GetActivityYearsAsync()
    {
        using var op = BlocwerkMetrics.TimeOperation("Progression.GetActivityYears");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();

            var zone = PersonDay.Zone(user.TimeZoneId);
            var firstAttempt = await db.Attempts
                .Where(a => a.UserId == user.Id).OrderBy(a => a.Timestamp).Select(a => new { a.Timestamp, a.TimeIsWallClock }).FirstOrDefaultAsync();
            var minHangboard = await db.HangboardSessions
                .Where(h => h.UserId == user.Id).Select(h => (DateTimeOffset?)h.Timestamp).MinAsync();
            var minPullup = await db.PullupSessions
                .Where(p => p.UserId == user.Id).Select(p => (DateTimeOffset?)p.Timestamp).MinAsync();
            var minExternal = await db.ExternalAscents
                .Where(a => a.UserId == user.Id).Select(a => (DateTimeOffset?)a.LoggedAt).MinAsync();
            var minGym = await db.GymAscents
                .Where(a => a.UserId == user.Id).Select(a => (DateTimeOffset?)a.LoggedAt).MinAsync();

            var earliestYears = new List<int>();
            if (minGym.HasValue)
            {
                earliestYears.Add(PersonDay.Of(minGym.Value, zone).Year);
            }

            if (firstAttempt is not null)
            {
                earliestYears.Add(PersonDay.Of(PersonDay.InstantOf(firstAttempt.Timestamp, firstAttempt.TimeIsWallClock, zone), zone).Year);
            }

            if (minHangboard.HasValue)
            {
                earliestYears.Add(PersonDay.Of(minHangboard.Value, zone).Year);
            }

            if (minPullup.HasValue)
            {
                earliestYears.Add(PersonDay.Of(minPullup.Value, zone).Year);
            }

            // Imported ascents are anchored to a recovered local day, so read their year the same way.
            if (minExternal.HasValue)
            {
                earliestYears.Add(PersonDay.OfImport(minExternal.Value).Year);
            }

            var currentYear = PersonDay.Of(DateTimeOffset.UtcNow, zone).Year;
            if (earliestYears.Count == 0)
            {
                return [currentYear];
            }

            var earliest = Math.Min(earliestYears.Min(), currentYear);
            var years = new List<int>();
            for (var y = earliest; y <= currentYear; y++)
            {
                years.Add(y);
            }

            return years;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>
    /// Shared per-day activity bucketing over an inclusive <paramref name="startDate"/>..<paramref name="endDate"/>
    /// range: loads the user's attempts, training and imported ascents in that range and emits one
    /// <see cref="DayActivity"/> per day with a 0–4 intensity.
    /// </summary>
    private async Task<List<DayActivity>> ComputeActivityGridAsync(DateOnly startDate, DateOnly endDate, string operationName)
    {
        using var op = BlocwerkMetrics.TimeOperation(operationName);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();

            // A day more on each side: what is stored of a picked time is up to 14 hours from its instant, and an imported
            // day can round up. What falls on no day of the range is left out below.
            var zone = PersonDay.Zone(user.TimeZoneId);
            var since = PersonDay.Start(startDate, zone).AddDays(-1);
            var until = PersonDay.End(endDate, zone).AddDays(1);

            var attempts = (await db.Attempts
                .Where(a => a.UserId == user.Id && a.Timestamp >= since && a.Timestamp < until)
                .Select(a => new { a.Timestamp, a.TimeIsWallClock })
                .ToListAsync())
                .Select(a => PersonDay.InstantOf(a.Timestamp, a.TimeIsWallClock, zone));

            var hangboard = await db.HangboardSessions
                .Where(h => h.UserId == user.Id && h.Timestamp >= since && h.Timestamp < until)
                .Select(h => h.Timestamp)
                .ToListAsync();

            var pullups = await db.PullupSessions
                .Where(p => p.UserId == user.Id && p.Timestamp >= since && p.Timestamp < until)
                .Select(p => p.Timestamp)
                .ToListAsync();

            // Imported TopLogger ascents are date-anchored at local midnight (stored as UTC), so bucket
            // them at noon of their recovered local day — otherwise a UTC-day grid lights the wrong day.
            var external = await db.ExternalAscents
                .Where(a => a.UserId == user.Id && a.LoggedAt >= since && a.LoggedAt < until)
                .Select(a => a.LoggedAt)
                .ToListAsync();
            var externalStamps = external
                .Select(t => PersonDay.At(PersonDay.OfImport(t).ToDateTime(new TimeOnly(12, 0)), zone));

            // Climbs logged by grade carry their real time, like attempts.
            var gym = await db.GymAscents
                .Where(a => a.UserId == user.Id && a.LoggedAt >= since && a.LoggedAt < until)
                .Select(a => a.LoggedAt)
                .ToListAsync();

            var byDay = attempts.Concat(hangboard).Concat(pullups).Concat(externalStamps).Concat(gym).ToLookup(t => PersonDay.Of(t, zone));

            var result = new List<DayActivity>();
            for (var date = startDate; date <= endDate; date = date.AddDays(1))
            {
                result.Add(new DayActivity(date, DayIntensity([.. byDay[date]])));
            }

            return result;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>Maps a day's timestamps to a 0–4 heatmap intensity from its span and count.</summary>
    private static int DayIntensity(List<DateTimeOffset> dayStamps)
    {
        if (dayStamps.Count == 0)
        {
            return 0;
        }

        var span = dayStamps.Max() - dayStamps.Min();
        var count = dayStamps.Count;

        if (span.TotalMinutes >= 90 || count >= 15)
        {
            return 4;
        }

        if (span.TotalMinutes >= 60 || count >= 10)
        {
            return 3;
        }

        if (span.TotalMinutes >= 30 || count >= 5)
        {
            return 2;
        }

        return 1;
    }

    public async Task<DaySummary> GetDaySummaryAsync(DateOnly date)
    {
        using var op = BlocwerkMetrics.TimeOperation("Progression.GetDaySummary");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();

            var zone = PersonDay.Zone(user.TimeZoneId);
            var dayStart = PersonDay.Start(date, zone);
            var dayEnd = PersonDay.End(date, zone);

            // A picked time is stored up to 14 hours from its instant.
            var attempts = (await db.Attempts
                .Include(a => a.Boulder)
                .Where(a => a.UserId == user.Id && a.Timestamp >= dayStart.AddDays(-1) && a.Timestamp < dayEnd.AddDays(1))
                .ToListAsync())
                .Where(a => PersonDay.Of(InstantOf(a), zone) == date)
                .ToList();
            DateTimeOffset InstantOf(Attempt a) => PersonDay.InstantOf(a.Timestamp, a.TimeIsWallClock, zone);

            var levels = await LevelNamesAsync(db, user, attempts);
            var boulders = attempts
                .GroupBy(a => a.BoulderId)
                .Select(g =>
                {
                    var best = BestAttempt.Of(g);
                    return new BoulderAttemptSummary(g.First().Boulder.Name, best.Grade, best.Type, g.Count(), best.Laps) { Level = levels.GetValueOrDefault(g.Key) };
                })
                .ToList();

            var hangboard = await db.HangboardSessions
                .Where(h => h.UserId == user.Id && h.Timestamp >= dayStart && h.Timestamp < dayEnd)
                .ToListAsync();

            var pullups = await db.PullupSessions
                .Where(p => p.UserId == user.Id && p.Timestamp >= dayStart && p.Timestamp < dayEnd)
                .ToListAsync();

            // Imported TopLogger ascents belonging to this LOCAL day (their UTC instant sits on the
            // previous day). One row per climb, matching the native grouping above.
            var extStart = new DateTimeOffset(date.AddDays(-1).ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
            var extEnd = new DateTimeOffset(date.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
            var externalAscents = (await db.ExternalAscents
                .Where(a => a.UserId == user.Id && a.LoggedAt >= extStart && a.LoggedAt < extEnd)
                .ToListAsync())
                .Where(a => PersonDay.OfImport(a.LoggedAt) == date)
                .ToList();
            boulders.AddRange(externalAscents
                .GroupBy(a => a.ClimbId ?? a.ExternalId)
                .Select(g =>
                {
                    var best = g.OrderByDescending(a => a.Type).First();
                    return new BoulderAttemptSummary(
                        ExternalClimbLabel(best.ClimbName, best.MappedGrade), best.MappedGrade, g.Max(a => a.Type), g.Count());
                }));

            var gymAscents = await db.GymAscents
                .Where(a => a.UserId == user.Id && a.LoggedAt >= dayStart && a.LoggedAt < dayEnd)
                .ToListAsync();
            boulders.AddRange(GymAscentStats.Rows(gymAscents));

            TimeSpan? sessionDuration = null;
            var allTimestamps = attempts.Select(InstantOf)
                .Concat(gymAscents.Select(a => a.LoggedAt))
                .Concat(hangboard.Select(h => h.Timestamp))
                .Concat(pullups.Select(p => p.Timestamp))
                .ToList();

            if (allTimestamps.Count >= 2)
            {
                sessionDuration = allTimestamps.Max() - allTimestamps.Min();
            }

            return new DaySummary(date, boulders, hangboard, pullups, sessionDuration);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task UpdateProgressionWindowAsync(int days)
    {
        using var op = BlocwerkMetrics.TimeOperation("Progression.UpdateWindow");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();

            var dbUser = await db.Users.FirstAsync(u => u.Id == user.Id);
            dbUser.ProgressionWindowDays = Math.Clamp(days, 7, 365);
            await db.SaveChangesAsync();

            // The current-user service caches the User for the scope; drop it so the re-render that
            // recomputes progression reads the new window rather than the stale cached one.
            _currentUserService.InvalidateCache();
            _logger.LogInformation("Progression window updated to {WindowDays} days for {UserId}", dbUser.ProgressionWindowDays, user.Id);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task UpdateProgressionGroupingAsync(ProgressionGroupBy groupBy)
    {
        using var op = BlocwerkMetrics.TimeOperation("Progression.UpdateGrouping");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();

            var dbUser = await db.Users.FirstAsync(u => u.Id == user.Id);
            dbUser.ProgressionGroupBy = groupBy;
            await db.SaveChangesAsync();

            _currentUserService.InvalidateCache();
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<List<ActivitySummary>> GetActivitiesAsync()
    {
        using var op = BlocwerkMetrics.TimeOperation("Activity.List");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            var cutoff = DateTimeOffset.UtcNow.AddDays(-user.ProgressionWindowDays);

            // Walls without their photo blobs, attached first so the tracked activities pick them up by
            // fix-up: Include(a => a.Wall) repeated every wall's photos for each joined activity row.
            await db.AttachVisibleWallsWithoutPhotosAsync();
            var activities = await db.Activities
                .Include(a => a.ExternalGym)
                .Where(a => a.UserId == user.Id && a.StartedAt >= cutoff)
                .OrderByDescending(a => a.StartedAt)
                .ToListAsync();

            if (activities.Count == 0)
            {
                return [];
            }

            var ids = activities.Select(a => a.Id).ToList();

            var counts = await ActivityItemCounts.LoadAsync(db, ids);
            var days = await ActivityDays.LoadAsync(db, ids, PersonDay.Zone(user.TimeZoneId));
            var sections = await SectionPlaces.NamesAsync(db, activities, user.Id);

            return activities.Select(a => new ActivitySummary(
                a.Id,
                days.Of(a),
                a.StartedAt,
                ActivityDuration.Minutes(a),
                counts.Boulders(a.Id),
                counts.Hangboard(a.Id),
                counts.Pullups(a.Id),
                WallLabel(a, sections),
                a.ExternalGym?.Name,
                ShownEffort(a),
                Activity.ShownEffortSource(ShownEffort(a), a.EffortSource),
                a.SessionRating)).ToList();
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<ActivityDetail?> GetActivityAsync(Guid activityId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Activity.Get");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            await db.AttachVisibleWallsWithoutPhotosAsync();
            var activity = await db.Activities
                .Include(a => a.ExternalGym)
                .FirstOrDefaultAsync(a => a.Id == activityId && a.UserId == user.Id);

            if (activity == null)
            {
                return null;
            }

            var attempts = await db.Attempts
                .Include(a => a.Boulder)
                .Where(a => a.ActivityId == activityId)
                .ToListAsync();

            var levels = await LevelNamesAsync(db, user, attempts);
            var boulders = attempts
                .GroupBy(a => a.BoulderId)
                .Select(g =>
                {
                    var best = BestAttempt.Of(g);
                    return new BoulderAttemptSummary(g.First().Boulder.Name, best.Grade, best.Type, g.Count(), best.Laps) { Level = levels.GetValueOrDefault(g.Key) };
                })
                .ToList();

            // Imported sessions list their climbs from the external ascents (one row per ascent),
            // using the mapped Font grade so the same grade badge renders as for native boulders.
            var ascents = await db.ExternalAscents
                .Where(a => a.ActivityId == activityId)
                .OrderByDescending(a => a.Type)
                .ToListAsync();

            // TopLogger climbs are usually unnamed (ClimbName defaults to "Unknown climb"); show the
            // mapped Font grade as the label instead so the row reads as e.g. "6B" rather than "Unknown climb".
            boulders.AddRange(ascents.Select(a =>
                new BoulderAttemptSummary(ExternalClimbLabel(a.ClimbName, a.MappedGrade), a.MappedGrade, a.Type, 1)));

            boulders.AddRange(GymAscentStats.Rows(await db.GymAscents.Where(a => a.ActivityId == activityId).ToListAsync()));

            var hangboard = await db.HangboardSessions.Where(h => h.ActivityId == activityId).ToListAsync();
            var pullups = await db.PullupSessions.Where(p => p.ActivityId == activityId).ToListAsync();

            var sessions = await db.ClimbingSessions
                .Where(s => s.ActivityId == activityId && s.UserId == user.Id)
                .OrderBy(s => s.StartedAt)
                .Select(s => new ActivitySession(s.Id, s.AddedAfterwards, s.StartedAt, s.EndedAt))
                .ToListAsync();

            var days = await ActivityDays.LoadAsync(db, [activityId], PersonDay.Zone(user.TimeZoneId));
            var sections = await SectionPlaces.NamesAsync(db, [activity], user.Id);
            return new ActivityDetail(
                activity.Id,
                days.Of(activity),
                activity.StartedAt,
                ActivityDuration.Minutes(activity),
                activity.DurationMinutes.HasValue,
                boulders,
                hangboard,
                pullups,
                WallLabel(activity, sections),
                activity.ExternalGym?.Name,
                ShownEffort(activity),
                Activity.ShownEffortSource(ShownEffort(activity), activity.EffortSource),
                ActivityTimes.Of(activity).Source,
                activity.SessionRating,
                days.HasStartTime(activity),
                days.PickedStart(activity),
                sessions);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task UpdateActivityDurationAsync(Guid activityId, int minutes)
    {
        using var op = BlocwerkMetrics.TimeOperation("Activity.UpdateDuration");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            var activity = await db.Activities.FirstOrDefaultAsync(a => a.Id == activityId && a.UserId == user.Id);
            if (activity == null)
            {
                throw new InvalidOperationException("Activity not found");
            }

            activity.DurationMinutes = Math.Clamp(minutes, 0, 24 * 60);
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<IReadOnlyList<WallLeaderboardEntry>> GetWallLeaderboardAsync(Guid wallId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Progression.GetWallLeaderboard", wallId);
        try
        {
            var members = await _wallService.GetMembersAsync(wallId);
            if (members.Count == 0)
            {
                return [];
            }

            // Defence-in-depth: the leaderboard is UI-gated to members, but the service must not
            // hand a wall's board to a non-member. Reuse the members already loaded — no extra query.
            var currentUser = await _currentUserService.GetCurrentUserAsync();
            if (currentUser is null || !members.Any(m => m.UserId == currentUser.Id))
            {
                return [];
            }

            await using var db = await _dbContextFactory.CreateDbContextAsync();

            var scoreCutoff = DateTimeOffset.UtcNow.AddDays(-RatingWindowDays);

            // ONE query for the whole wall: every attempt on a boulder that belongs to this wall,
            // materialised with its boulder so the scoring helpers can read the grade. Grouped per
            // user in memory below — no per-member round-trips.
            var wallAttempts = await db.Attempts
                .Include(a => a.Boulder)
                .Where(a => a.Boulder.WallId == wallId)
                .ToListAsync();

            // ONE query for the wall's activities; volume is summed per user in memory.
            var wallActivities = await db.Activities
                .Where(a => a.WallId == wallId)
                .ToListAsync();

            var disputes = await GradeDisputes.LoadAsync(db, wallAttempts);
            var attemptsByUser = wallAttempts
                .GroupBy(a => a.UserId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var volumeByUser = wallActivities
                .GroupBy(a => a.UserId)
                .ToDictionary(g => g.Key, g => g.Sum(ActivityDuration.SharedMinutes));

            var entries = new List<WallLeaderboardEntry>(members.Count);
            foreach (var member in members)
            {
                var attempts = attemptsByUser.GetValueOrDefault(member.UserId) ?? [];

                var (hardestGrade, hardestScore) = HardestSend(attempts);
                var score = (int)Math.Round(CalculateBoulderScore(
                    attempts.Where(a => a.Timestamp >= scoreCutoff).ToList(), disputes));
                var volume = volumeByUser.GetValueOrDefault(member.UserId);

                entries.Add(new WallLeaderboardEntry(
                    member.UserId,
                    member.User?.Name ?? "Unknown",
                    member.User?.HasAvatar ?? false,
                    hardestGrade,
                    hardestScore,
                    score,
                    volume));
            }

            return entries
                .OrderByDescending(e => e.Score)
                .ToList();
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>
    /// The member's hardest send over the given (already wall-scoped) attempts: the best entry per
    /// boulder (<see cref="BestAttempt"/>) decides whether it counts, and the flash bonus is folded into the numeric score used
    /// for sorting. Returns (null, 0) when there is no send.
    /// </summary>
    private static (string? Grade, int Score) HardestSend(List<Attempt> attempts)
    {
        string? grade = null;
        var score = 0;
        foreach (var boulderGroup in attempts.GroupBy(a => a.BoulderId))
        {
            var best = BestAttempt.Of(boulderGroup);
            if (best.Score > score)
            {
                score = best.Score;
                grade = best.Grade;
            }
        }

        return (grade, score);
    }

    /// <summary>Native-only rating (wall leaderboard). External ascents are gym-scoped, not wall-scoped.</summary>
    private static double CalculateBoulderScore(List<Attempt> attempts, GradeDisputes disputes) =>
        CalculateBoulderScore(attempts, disputes, [], []);

    /// <summary>
    /// Rolling boulder rating: the top-10 highest send scores across native attempts, imported ascents and
    /// climbs logged by grade in a gym (<see cref="GymAscentStats.SendScores"/>), averaged. Both go through the same <see cref="GradeScoring"/> path; imported ascents
    /// scored via their resolved <see cref="ExternalAscent.MappedGrade"/>. Distinct climbs only, so a
    /// climb logged twice never double-counts.
    /// </summary>
    private static double CalculateBoulderScore(List<Attempt> attempts, GradeDisputes disputes, List<ExternalAscent> ascents, IEnumerable<int> gymScores)
    {
        var scores = NativeSendScores(attempts, disputes)
            .Concat(ExternalSendScores(ascents))
            .Concat(gymScores)
            .OrderByDescending(s => s)
            .Take(10)
            .ToList();

        if (scores.Count == 0)
        {
            return 0;
        }

        return scores.Average();
    }

    /// <summary>Best send score per native boulder (0 filtered out — non-sends and ungradable).</summary>
    private static IEnumerable<int> NativeSendScores(List<Attempt> attempts, GradeDisputes disputes) =>
        attempts
            .GroupBy(a => a.BoulderId)
            .Select(g => disputes.Points(g.First().Boulder, BestAttempt.Of(g)))
            .Where(s => s > 0);

    /// <summary>
    /// Best send score per imported climb: only successful ascents (Send/Flash) with a resolved grade,
    /// deduped by TopLogger climb id (falling back to the tick id when absent) so repeated sends of the
    /// same climb count once — mirroring native scoring's group-by-boulder, not per individual tick.
    /// </summary>
    /// <summary>
    /// Display label for an imported ascent: the climb name when it is a real name, otherwise the mapped
    /// Font grade (e.g. "6B"), or "Ungraded" when no grade resolved. TopLogger climbs are usually unnamed
    /// (stored as "Unknown climb"), so a grade label reads far better than a repeated placeholder.
    /// </summary>
    private static string ExternalClimbLabel(string? climbName, string? mappedGrade) =>
        string.IsNullOrEmpty(climbName) || climbName == "Unknown climb"
            ? (mappedGrade ?? "Ungraded")
            : climbName;

    private static IEnumerable<int> ExternalSendScores(List<ExternalAscent> ascents) =>
        ascents
            .Where(a => a.Type >= AttemptType.Send && !a.NeedsGradeMapping && !string.IsNullOrEmpty(a.MappedGrade))
            .GroupBy(a => a.ClimbId ?? a.ExternalId)
            .Select(g =>
            {
                var bestType = g.Max(a => a.Type);
                var best = g.First(a => a.Type == bestType);
                return GradeScoring.GetScore(best.MappedGrade, bestType == AttemptType.Flash);
            })
            .Where(s => s > 0);

    /// <summary>Scores training by its volume. A session's time and repetitions are totals over all its sets, so the sets are no factor.</summary>
    private static double CalculateTrainingScore(List<HangboardSession> hangboard, List<PullupSession> pullups)
    {
        double score = 0;
        foreach (var h in hangboard)
        {
            score += h.Duration.TotalSeconds * (1 + (h.AdditionalWeightKg / 20.0)) / (h.EdgeSizeMm / 10.0);
        }

        foreach (var p in pullups)
        {
            score += p.Repetitions * (1 + (p.AdditionalWeightKg / 10.0));
        }

        return score;
    }

    /// <summary>
    /// The label for an activity's wall, which is not always the wall's name.
    /// </summary>
    /// <remarks>
    /// The activity rows are the user's own and are never filtered by wall, but the WALL behind one
    /// can be invisible in this context — a kiosk session sees only the tablet's wall, and a user who
    /// has left a wall no longer passes its membership filter — so <c>Include(a =&gt; a.Wall)</c>
    /// yields null while <see cref="Activity.WallId"/> is still set. Rendering that as nothing made
    /// the row read as a training-only activity, which it is not. Naming the wall is not an option
    /// (the whole point of the filter is that this context may not see it), so it is named as what it
    /// is: some other wall. An activity with no wall at all still gets null, unless it has climbs
    /// in a gym: <see cref="SectionPlaces"/> names the gyms the reader may read, and climbs in the sections of others are on
    /// some other wall too.
    /// </remarks>
    private static string? WallLabel(Activity a, IReadOnlyDictionary<Guid, string?> sections)
    {
        if (a.Wall?.Name is { } name)
        {
            return name;
        }

        var inSections = sections.TryGetValue(a.Id, out var section);
        return section ?? (inSections || a.WallId is not null ? OtherWallLabel : null);
    }

    /// <summary>Stands in for a wall this session may not see. Deliberately names no wall.</summary>
    private const string OtherWallLabel = "another wall";

    private static List<ProgressionBucket> BuildBuckets(
        ProgressionGroupBy groupBy,
        DateTimeOffset cutoff,
        List<Attempt> attempts,
        GradeDisputes disputes,
        List<ExternalAscent> ascents,
        List<GymAscent> gymAscents,
        List<HangboardSession> hangboard,
        List<PullupSession> pullups,
        List<(DateOnly Day, int Minutes)> volume,
        TimeZoneInfo zone)
    {
        var start = PersonDay.Of(cutoff, zone);
        var end = PersonDay.Of(DateTimeOffset.UtcNow, zone);
        var climbs = attempts.Select(a => (Attempt: a, At: PersonDay.InstantOf(a.Timestamp, a.TimeIsWallClock, zone))).ToList();
        var imports = ascents.Select(a => (Ascent: a, At: PersonDay.At(PersonDay.OfImport(a.LoggedAt).ToDateTime(new TimeOnly(12, 0)), zone))).ToList();

        var buckets = new List<ProgressionBucket>();
        foreach (var (bucketStart, bucketEnd, label) in ProgressionPeriods.Enumerate(groupBy, start, end))
        {
            var from = PersonDay.Start(bucketStart, zone);
            var to = PersonDay.End(bucketEnd, zone);

            // Boulder: rolling rating as of the end of the bucket — every send in the trailing
            // rating window counts, so the curve is continuous and smooth rather than spiky.
            var ratingAttempts = climbs.Where(c => c.At >= to.AddDays(-RatingWindowDays) && c.At < to).Select(c => c.Attempt).ToList();
            var ratingAscents = imports.Where(i => i.At >= to.AddDays(-RatingWindowDays) && i.At < to).Select(i => i.Ascent).ToList();
            // Training/volume: only this period's own items.
            var bucketHang = hangboard.Where(h => h.Timestamp >= from && h.Timestamp < to).ToList();
            var bucketPull = pullups.Where(p => p.Timestamp >= from && p.Timestamp < to).ToList();
            var bucketVolume = volume.Where(v => v.Day >= bucketStart && v.Day <= bucketEnd).Sum(v => v.Minutes);

            var ratingGym = GymAscentStats.SendScores(gymAscents.Where(a => a.LoggedAt >= to.AddDays(-RatingWindowDays) && a.LoggedAt < to));
            var bScore = CalculateBoulderScore(ratingAttempts, disputes, ratingAscents, ratingGym);
            var tScore = CalculateTrainingScore(bucketHang, bucketPull);

            buckets.Add(new ProgressionBucket(
                bucketStart,
                bucketEnd,
                label,
                bScore > 0 ? bScore : null,
                GradeScoring.ScoreToGrade(bScore),
                bucketHang.Count + bucketPull.Count > 0 ? tScore : null,
                bucketVolume));
        }

        return buckets;
    }
}
