using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// A retrospective training activity: one cluster of the user's logged events (boulder attempts,
/// hangboard and pull-up sessions) that happened close together in time. Events are grouped into
/// an activity by <see cref="Helpers.ActivityGrouping"/> (a ~4h inactivity gap, or the day boundary,
/// starts a new one). Distinct from the live "on the wall now" <see cref="ClimbingSession"/>.
/// </summary>
public class Activity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    [ForeignKey(nameof(UserId))]
    public User User { get; set; } = null!;

    /// <summary>The main bouldering wall of the activity, if any. Null for training-only activities.</summary>
    public Guid? WallId { get; set; }

    [ForeignKey(nameof(WallId))]
    public Wall? Wall { get; set; }

    /// <summary>The external gym of the activity, if any. Set on imported activities in place of a wall.</summary>
    public Guid? ExternalGymId { get; set; }

    [ForeignKey(nameof(ExternalGymId))]
    public ExternalGym? ExternalGym { get; set; }

    /// <summary>Timestamp of the earliest event in the activity.</summary>
    public DateTimeOffset StartedAt { get; set; }

    /// <summary>Timestamp of the latest event in the activity. Grows as events are attached.</summary>
    public DateTimeOffset LastEventAt { get; set; }

    /// <summary>
    /// User-edited duration in minutes. When null the duration is derived from the timed start and end, else from
    /// <see cref="LastEventAt"/> − <see cref="StartedAt"/>.
    /// </summary>
    public int? DurationMinutes { get; set; }

    /// <summary>Better start than the logged items give, if known; set exactly when <see cref="TimeSource"/> is not Events.</summary>
    public DateTimeOffset? TimedStart { get; set; }

    /// <summary>
    /// Better end than the logged items give; set together with <see cref="TimedStart"/>. It is the session's end, not a
    /// bound on the items: one logged afterwards may move <see cref="LastEventAt"/> past it without adding to the length.
    /// </summary>
    public DateTimeOffset? TimedEnd { get; set; }

    /// <summary>
    /// What <see cref="TimedStart"/> and <see cref="TimedEnd"/> are; never Health, whose times are kept beside them
    /// (see <see cref="Helpers.ActivityTimes"/>), so removing those gives these back.
    /// </summary>
    public ActivityTimeSource TimeSource { get; set; }

    /// <summary>Start of a workout from Apple Health, sent by the climber's phone after they opted in; wins over the session's.</summary>
    public DateTimeOffset? HealthStart { get; set; }

    /// <summary>End of that workout; set together with <see cref="HealthStart"/>.</summary>
    public DateTimeOffset? HealthEnd { get; set; }

    /// <summary>Goes up when the row changes, so a phone can tell that what it matched is out of date.</summary>
    public int Revision { get; set; }

    /// <summary>How hard it felt, 1 to 10 (see <see cref="Helpers.EffortScale"/>). Null when not rated.</summary>
    public int? Effort { get; set; }

    /// <summary>
    /// Where <see cref="Effort"/> came from; null when it never had one. A rating cleared in Blocwerk keeps
    /// <see cref="ActivityEffortSource.User"/>, so a phone's Health effort does not bring it back. Shown only beside an
    /// effort (see <see cref="ShownEffortSource"/>).
    /// </summary>
    public ActivityEffortSource? EffortSource { get; set; }

    /// <summary><see cref="EffortSource"/> as clients see it: null whenever there is no effort.</summary>
    public static ActivityEffortSource? ShownEffortSource(int? effort, ActivityEffortSource? source) => effort is null ? null : source;

    /// <summary>How good it was, 1 to 5 (see <see cref="Helpers.SessionRatingScale"/>). Null when not rated.</summary>
    public int? SessionRating { get; set; }
}
