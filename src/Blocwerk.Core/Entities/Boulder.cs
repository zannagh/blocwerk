using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

public class Boulder
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid WallId { get; set; }

    [ForeignKey(nameof(WallId))]
    public Wall Wall { get; set; } = null!;

    [Required]
    [MaxLength(256)]
    public required string Name { get; set; }

    [MaxLength(16)]
    public string? Grade { get; set; }

    /// <summary>
    /// The grades of two, three and more laps of a circuit, in that order (<see cref="Helpers.LapGrades"/>);
    /// <see cref="Grade"/> is the grade of one lap. Null for a boulder that is no circuit.
    /// </summary>
    public List<string>? LapGrades { get; set; }

    /// <summary>
    /// Only on a boulder of a deleted gym: the points a climb of it counted when the gym went, while its grade was disputed.
    /// Two entries per number of laps (not flashed, flashed), 0 where the set grade counts. The votes are gone, so this
    /// is what keeps the ratings where they were.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public List<int>? KeptPoints { get; set; }

    public Guid CreatedByUserId { get; set; }

    [ForeignKey(nameof(CreatedByUserId))]
    public User CreatedBy { get; set; } = null!;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Whether every kickboard foothold counts as on for this boulder.
    /// </summary>
    public bool KickboardFootholdsOn { get; set; } = true;

    /// <summary>
    /// When true the boulder has no dedicated footholds: every hand hold doubles as a
    /// foot hold, and marking a hold <see cref="HoldUsage.FootOnly"/> is invalid.
    /// </summary>
    public bool HandsFollowFeet { get; set; } = true;

    /// <summary>
    /// A hold color key from <c>HoldPalette</c>. When set, every hold on the wall of that
    /// color counts as a foothold for this boulder, on top of the boulder's own holds.
    /// </summary>
    [MaxLength(32)]
    public string? FootColorOnly { get; set; }

    /// <summary>
    /// When true, matching a hold (using two hands / hand and foot on the same hold) is not
    /// allowed for this boulder.
    /// </summary>
    public bool NoMatch { get; set; }

    /// <summary>
    /// A free-text rule the setter added to this boulder ("no kickboard", "start matched"). Plain text,
    /// at most <see cref="CustomRuleMaxLength"/> characters, trimmed; null when there is none.
    /// </summary>
    [MaxLength(CustomRuleMaxLength)]
    public string? CustomRule { get; set; }

    /// <summary>The longest custom rule, in characters.</summary>
    public const int CustomRuleMaxLength = 200;

    /// <summary>
    /// Derived from the boulder's foothold rules; kept so read-sites can keep asking the
    /// single "does this boulder define its own footholds?" question. A boulder that
    /// neither marks dedicated footholds nor names a foot color leaves the kickboard rule
    /// in charge.
    /// </summary>
    [NotMapped]
    public FootholdMode FootholdMode =>
        HandsFollowFeet && string.IsNullOrEmpty(FootColorOnly)
            ? FootholdMode.AllKickboard
            : FootholdMode.DefinedOnly;

    /// <summary>
    /// A draft is only visible to its creator until it is published.
    /// </summary>
    public bool IsDraft { get; set; }

    public DateTimeOffset? PublishedAt { get; set; }

    public bool IsArchived { get; set; }

    /// <summary>
    /// When the boulder went to the archive (by hand, or because an update took one of its holds away); null while it is
    /// not archived, and for boulders archived before this was recorded. The archive lists the latest first.
    /// </summary>
    public DateTimeOffset? ArchivedAt { get; set; }

    /// <summary>
    /// True when an update put the boulder in the archive (a hold of it was gone, or the wall was started over), not a
    /// person: a revision onto the current holds then brings it back out. A boulder archived by hand stays archived.
    /// </summary>
    public bool ArchivedByUpdate { get; set; }

    /// <summary>
    /// The style tags the boulder carries, any combination. Stays on the same row through revisions, so a boulder
    /// keeps its tags in every generation.
    /// </summary>
    public BoulderStyle Styles { get; set; }

    /// <summary>
    /// The prominent hold types somebody set on the boulder, any combination (grips and hooks); none leaves it to the
    /// boulder's holds (<c>BoulderHoldTypes.Effective</c>). Stays on the same row through revisions, as the style tags do.
    /// </summary>
    public BoulderHoldType HoldTypes { get; set; }

    /// <summary>Voted styles a gym does not show on this boulder of its own.</summary>
    public BoulderStyle HiddenStyles { get; set; }

    /// <summary>Voted hold types a gym does not show on it.</summary>
    public BoulderHoldType HiddenHoldTypes { get; set; }

    /// <summary>The gym's own grade of a section boulder (<see cref="GymGradeLevel"/>), beside <see cref="Grade"/>.</summary>
    public Guid? GradeLevelId { get; set; }

    /// <summary>With a level: whether <see cref="Grade"/> is the boulder's own, else only the level's rough one.</summary>
    public bool GradeIsExact { get; set; }

    /// <summary>The colour of its holds in a gym's section, a key of <c>SectionColors</c>; null on a wall, where the holds have theirs.</summary>
    [MaxLength(32)]
    public string? HoldColor { get; set; }

    /// <summary>The day it was set, as far as whoever added it to a gym's section knew; null on a wall.</summary>
    public DateOnly? SetOn { get; set; }

    /// <summary>
    /// Set while a boulder in a gym's section is taken down, and by whom: it is archived then, and only the gym's people and
    /// whoever added it still read it. Null for one that is archived as usual, which everybody reads, and on a wall.
    /// </summary>
    public BoulderTakeDown? TakenDown { get; set; }

    public bool IsHistoric { get; set; }

    /// <summary>
    /// True when a hold was taken out of the boulder (deleted, or moved too far by a wall update) and nobody has chosen or
    /// signed off its holds since: what is left of it is not what was set, so "Mark unchanged" never brings it back to the
    /// wall. One that is in use has it only while it waits for that review.
    /// </summary>
    public bool LostHold { get; set; }

    public bool NeedsReview { get; set; }

    public int Generation { get; set; }

    /// <summary>
    /// The boulder this one is a variant of, on the same wall. Always one level deep: a parent has variants, a variant
    /// has none of its own. Null for a parent and for a boulder outside any family.
    /// </summary>
    public Guid? ParentBoulderId { get; set; }

    /// <summary>Where the boulder is on the floor of its section's map, in that floor's units; null until somebody places it.</summary>
    public double? PlanX { get; set; }

    /// <inheritdoc cref="PlanX"/>
    public double? PlanY { get; set; }

    public ICollection<BoulderHold> BoulderHolds { get; set; } = [];

    public ICollection<Attempt> Attempts { get; set; } = [];

    public ICollection<BoulderComment> Comments { get; set; } = [];

    public ICollection<BetaVideo> BetaVideos { get; set; } = [];

    public ICollection<GradeProposal> GradeProposals { get; set; } = [];

    public ICollection<BoulderRating> Ratings { get; set; } = [];

    public ICollection<BoulderFavorite> Favorites { get; set; } = [];

    /// <summary>The users who marked this boulder as one of their projects.</summary>
    public ICollection<BoulderProject> Projects { get; set; } = [];

    /// <summary>
    /// Who set the boulder on the wall (one or more co-setters). Distinct from
    /// <see cref="CreatedBy"/>, which is whoever added it in the app.
    /// </summary>
    public ICollection<BoulderSetter> Setters { get; set; } = [];
}
