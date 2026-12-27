using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.Sessions;

namespace Blocwerk.Core.Entities;

/// <summary>
/// A climbing session: the user has told the app they are on a wall, in a gym, or climbing in no place the app
/// knows, right now. It is deliberately lightweight — a start time and the place — and auto-closes once it goes
/// quiet, so a forgotten session never runs forever. One added afterwards is stored already ended.
/// </summary>
public class ClimbingSession
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    [ForeignKey(nameof(UserId))]
    public User User { get; set; } = null!;

    /// <summary>The wall of a wall session. A session has this, <see cref="GymId"/> or neither, never both.</summary>
    public Guid? WallId { get; set; }

    [ForeignKey(nameof(WallId))]
    public Wall? Wall { get; set; }

    /// <summary>The gym of a gym session, where climbs are logged by grade (<see cref="GymAscent"/>).</summary>
    public Guid? GymId { get; set; }

    [ForeignKey(nameof(GymId))]
    public Gym? Gym { get; set; }

    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>When the session was closed, or null while it is still live.</summary>
    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>
    /// Closed by the app rather than ended by the climber (see <see cref="Services.SessionService"/>): the end
    /// is the last sign of climbing, and the session is no measure of any activity's length.
    /// </summary>
    public bool AutoClosed { get; set; }

    /// <summary>
    /// Where the climber ended it or added it afterwards; starting the next session ends this one there. Null while live,
    /// when auto-closed, when an API key did it, and for sessions from before this was noted.
    /// </summary>
    public SessionSide? EndedFrom { get; set; }

    /// <summary>Added once it was over, never live: it says nothing about whether its climber is climbing now.</summary>
    public bool AddedAfterwards { get; set; }

    /// <summary>
    /// When the climber opened this session added afterwards for logging, or null once they finished logging it (and for
    /// every other session). At most one per person: while it is set, climbs that name it take its day, and no live session
    /// starts. It never counts as climbing now.
    /// </summary>
    public DateTimeOffset? LoggingOpenedAt { get; set; }

    /// <summary>The history entry this session belongs to; null while live, when too short and when auto-closed.</summary>
    public Guid? ActivityId { get; set; }

    [ForeignKey(nameof(ActivityId))]
    public Activity? Activity { get; set; }

    /// <summary>The boulder the climber is trying today; unset once that boulder is deleted.</summary>
    public Guid? ProjectBoulderId { get; set; }

    /// <summary>When the climber last said they are still climbing; inactivity counts from here.</summary>
    public DateTimeOffset? KeptAt { get; set; }

    /// <summary>Filled on read: <see cref="ProjectBoulderId"/> as the owner may see it, null when archived.</summary>
    [NotMapped]
    public SessionProject? Project { get; set; }

    /// <summary>Filled on read: the name of the gym of a gym session. <see cref="Gym"/> itself is never loaded onto a session.</summary>
    [NotMapped]
    public string? GymName { get; set; }

    /// <summary>Filled on read: when inactivity would close the session, null once ended.</summary>
    [NotMapped]
    public DateTimeOffset? ClosesAt { get; set; }

    /// <summary>
    /// The replay key a client sent with the write (a phone's offline queue), unique per user: the same key again returns
    /// this row instead of saving a second one. Null for writes that came without one.
    /// </summary>
    public Guid? ClientRequestId { get; set; }
}
