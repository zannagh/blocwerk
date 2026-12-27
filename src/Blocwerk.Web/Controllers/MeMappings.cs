using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Controllers;

/// <summary>Projects the domain types onto the user API's wire shapes.</summary>
internal static class MeMappings
{
    public static SessionResponse ToResponse(this ClimbingSession session)
    {
        return new SessionResponse(
            session.Id,
            session.WallId,
            session.StartedAt,
            session.EndedAt,
            session.Wall?.Name,
            session.Project is { } project
                ? new SessionProjectResponse(project.BoulderId, project.WallId, project.Name, project.Grade, project.LapGrades)
                : null,
            session.ClosesAt,
            session.GymId,
            session.GymName,
            session.LoggingOpenedAt);
    }

    /// <summary>The session with its kind of place, for the routes that answer a session anywhere.</summary>
    public static PlacedSessionResponse ToPlacedResponse(this ClimbingSession session) => new(session.ToResponse(), session.ActivityId);

    public static AttemptResponse ToResponse(this Attempt attempt)
    {
        return new AttemptResponse(
            attempt.Id,
            attempt.BoulderId,
            attempt.Type.ToString(),
            attempt.Timestamp,
            attempt.Notes,
            attempt.ClientRequestId,
            attempt.ActivityId,
            attempt.Laps);
    }

    public static HangboardSessionResponse ToResponse(this HangboardSession session)
    {
        return new HangboardSessionResponse(
            session.Id,
            session.EdgeSizeMm,
            session.AdditionalWeightKg,
            session.Duration.TotalSeconds,
            session.Sets,
            session.Timestamp,
            session.Notes);
    }

    public static PullupSessionResponse ToResponse(this PullupSession session)
    {
        return new PullupSessionResponse(
            session.Id,
            session.Repetitions,
            session.AdditionalWeightKg,
            session.Sets,
            session.Timestamp,
            session.Notes);
    }

    public static BoulderAttemptSummaryResponse ToResponse(this BoulderAttemptSummary summary)
    {
        return new BoulderAttemptSummaryResponse(
            summary.BoulderName,
            summary.Grade,
            summary.BestResult.ToString(),
            summary.AttemptCount,
            summary.Laps);
    }

    public static ActivitySummaryResponse ToResponse(this ActivitySummary summary)
    {
        return new ActivitySummaryResponse(
            summary.Id,
            summary.Date,
            summary.StartedAt,
            summary.DurationMinutes,
            summary.BoulderCount,
            summary.HangboardCount,
            summary.PullupCount,
            summary.WallName,
            summary.GymName,
            summary.Effort,
            summary.EffortSource?.ToString(),
            summary.SessionRating);
    }

    public static ActivityDetailResponse ToResponse(this ActivityDetail detail)
    {
        return new ActivityDetailResponse(
            detail.Id,
            detail.StartedAt,
            detail.DurationMinutes,
            detail.DurationIsManual,
            detail.Boulders.Select(b => b.ToResponse()).ToList(),
            detail.Hangboard.Select(h => h.ToResponse()).ToList(),
            detail.Pullups.Select(p => p.ToResponse()).ToList(),
            detail.WallName,
            detail.GymName,
            detail.Effort,
            detail.EffortSource?.ToString(),
            detail.TimeSource.ToString(),
            detail.SessionRating,
            (detail.Sessions ?? []).Select(s => new ActivitySessionResponse(s.Id, s.AddedAfterwards, s.StartedAt, s.EndedAt)).ToList(),
            detail.OffersTickClimbs);
    }

    public static ProgressionResponse ToResponse(this UserProgression progression)
    {
        return new ProgressionResponse(
            progression.BoulderScore,
            progression.BoulderGrade,
            progression.TrainingScore,
            progression.WindowDays,
            progression.GroupBy.ToString(),
            progression.Buckets.Select(b => b.ToResponse()).ToList());
    }

    public static ProgressionBucketResponse ToResponse(this ProgressionBucket bucket)
    {
        return new ProgressionBucketResponse(
            bucket.Start,
            bucket.End,
            bucket.Label,
            bucket.BoulderScore,
            bucket.BoulderGrade,
            bucket.TrainingScore,
            bucket.VolumeMinutes);
    }

    public static DayActivityResponse ToResponse(this DayActivity activity)
    {
        return new DayActivityResponse(activity.Date, activity.Intensity);
    }
}
