// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services;

/// <summary>Reads and writes the boulders of a wall.</summary>
public partial interface IBoulderService
{
    /// <summary>
    /// Creates a boulder. <paramref name="handsFollowFeet"/> and <paramref name="footColorOnly"/>
    /// are the boulder's foothold rules; a <see cref="HoldUsage.FootOnly"/> mark is coerced
    /// to <see cref="HoldUsage.HandAndFoot"/> while hands follow feet.
    /// <para>
    /// Pass a client-minted <paramref name="id"/> when the call may be replayed from an offline
    /// queue: creation becomes an idempotent upsert on that id, so a second call with the same id
    /// (from the same creator) returns the boulder already stored instead of inserting a duplicate.
    /// </para>
    /// </summary>
    /// <remarks>
    /// <paramref name="setterUserIds"/> attributes the boulder to one or more setters (co-setters),
    /// distinct from the creator. Each id is validated as a member of the wall; non-members are
    /// skipped. Null or empty leaves the boulder without an explicit setter.
    /// <para>
    /// <paramref name="variantOfBoulderId"/> makes the new boulder a variant of that boulder, or of its parent when that
    /// boulder is a variant itself. It must be on the same wall; one deleted while the create waited in the offline queue
    /// leaves a plain boulder.
    /// </para>
    /// </remarks>
    Task<Boulder> CreateBoulderAsync(
        Guid wallId,
        string name,
        string? grade,
        List<BoulderHoldInput> holds,
        bool isDraft = false,
        bool kickboardFootholdsOn = true,
        bool handsFollowFeet = true,
        string? footColorOnly = null,
        Guid? id = null,
        bool noMatch = false,
        IReadOnlyList<Guid>? setterUserIds = null,
        string? customRule = null,
        BoulderStyle styles = BoulderStyle.None,
        Guid? variantOfBoulderId = null,
        bool keepOnOldWall = false,
        IReadOnlyList<string?>? lapGrades = null,
        bool filledInEarlier = false);

    /// <summary>
    /// Whether THIS session — a registered kiosk tablet with nobody signed in — satisfies every
    /// PERMISSION condition in <see cref="KioskAnonymousSetting"/> for creating a boulder on
    /// <paramref name="wallId"/>: a live kiosk key aimed at this very wall, the wall's opt-in, and
    /// that key's own flag. Exposed so a page can decide whether to offer the button without
    /// disagreeing with the server about who is allowed.
    /// </summary>
    /// <remarks>
    /// It is NOT the whole of what <see cref="CreateBoulderAsync"/> asks: the create ALSO consults
    /// the volume throttle, which this deliberately does not touch — a predicate a page may call on
    /// every render must not consume or advance throttle state. So a true here means "permitted",
    /// not "will succeed": a create can still be refused because the tablet is over its budget.
    /// </remarks>
    Task<bool> CanCreateAnonymouslyAsync(Guid wallId, CancellationToken ct = default);

    /// <summary>
    /// Makes a draft visible to everyone on the wall.
    /// </summary>
    Task<Boulder> PublishBoulderAsync(Guid boulderId);

    Task<Boulder?> GetBoulderAsync(Guid boulderId);

    Task<Boulder?> GetBoulderByShareTokenAsync(Guid boulderId, string shareToken);

    /// <summary>
    /// The generation the boulder should be SHOWN at in the historic ("Then") view, or null when it
    /// has no older state worth offering — i.e. the resolved generation is the wall's current one.
    /// </summary>
    /// <remarks>
    /// Per hold: its ANCESTOR's generation when cross-generation lineage records one, else the hold's
    /// own generation; the boulder's value is the MAX over its holds. The ancestor hop is what makes
    /// this correct — a hold CARRIED through a wall update gets a fresh row at the current generation,
    /// so the boulder's own hold generations reveal nothing about it having changed, and gating on
    /// them alone hid the toggle from exactly the boulders flagged because a hold changed. The hop is
    /// ONE generation back (the immediate predecessor), not transitively to the origin: the question
    /// is "how did it look before the change that flagged it".
    /// <para>
    /// Pass <paramref name="shareToken"/> to resolve it on the anonymous share-link path; that read
    /// is gated by the wall's share token exactly like <see cref="GetBoulderByShareTokenAsync"/>
    /// instead of by viewer membership, which an anonymous viewer has none of.
    /// </para>
    /// </remarks>
    Task<int?> GetHistoricGenerationAsync(Guid boulderId, string? shareToken = null, CancellationToken ct = default);

    /// <summary>
    /// The boulder's holds as they existed at <paramref name="generation"/>, for drawing it on that
    /// generation's photos. Null when the boulder cannot be read at all (unknown id, or no access) —
    /// deliberately distinct from an EMPTY list, which means "read fine, nothing of this boulder
    /// existed back then" and lets the caller tell a failure apart from a genuinely empty map.
    /// </summary>
    /// <remarks>
    /// Each hold is followed BACKWARDS through <see cref="Entities.HoldGenerationLink"/> (successor →
    /// predecessor) until a row at <paramref name="generation"/> is reached; a hold already at that
    /// generation maps to itself with no lineage needed. A hold whose chain never reaches the target
    /// did not exist then and is left out. The boulder's own <see cref="HoldType"/> /
    /// <see cref="HoldUsage"/> marks ride along, because they belong to the boulder rather than to
    /// any one generation of the wall.
    /// <para>
    /// This is what makes the historic view show a CARRIED boulder at all: such a boulder's holds are
    /// fresh rows at today's generation pointing at today's panels, so drawing them against the old
    /// generation's panels matches nothing and the overlay comes out empty.
    /// </para>
    /// <para>
    /// Pass <paramref name="shareToken"/> to resolve it on the anonymous share-link path, gated by
    /// the wall's share token exactly like <see cref="GetBoulderByShareTokenAsync"/> — drafts
    /// included: that path never returns an unpublished boulder, whoever holds the token.
    /// </para>
    /// </remarks>
    Task<IReadOnlyList<BoulderHoldAtGeneration>?> GetBoulderHoldsAtGenerationAsync(
        Guid boulderId, int generation, string? shareToken = null, CancellationToken ct = default);

    /// <summary>The holds of this boulder that moved at the last panel update, while it still needs review (removed ones first).</summary>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="shareToken">The wall's share token on the share path.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The moves.</returns>
    Task<IReadOnlyList<BoulderMoveView>> GetBoulderMovesAsync(Guid boulderId, string? shareToken = null, CancellationToken ct = default);

    Task<List<Boulder>> GetBouldersForWallAsync(Guid wallId, bool includeArchived = false);

    /// <summary>
    /// Which boulders currently use each hold on the wall, keyed by hold id. Holds that
    /// no boulder uses are absent from the map. Drafts are included — they are visible to
    /// every wall member — and flagged via <see cref="HoldUsageRef.IsDraft"/>.
    /// </summary>
    Task<Dictionary<Guid, List<HoldUsageRef>>> GetHoldUsageAsync(Guid wallId);

    /// <summary>
    /// Remaps a historic or draft boulder onto the current hold model, optionally renaming
    /// and regrading it. Attempts, comments and grade proposals are preserved. Null rule
    /// arguments leave the stored rule untouched; pass an empty string for
    /// <paramref name="footColorOnly"/> to clear the foot color rule.
    /// <para>
    /// When <paramref name="setterUserIds"/> is non-null it REPLACES the boulder's setter set
    /// (each id validated as a wall member; non-members skipped). Null leaves the setters untouched.
    /// </para>
    /// <para>
    /// <paramref name="lapGrades"/> are a circuit's grades for two and more laps: null leaves them untouched, an empty
    /// list makes the boulder no circuit.
    /// </para>
    /// <para>
    /// <paramref name="filledInEarlier"/> is for a form out of the offline queue or saved before an update: an in-between
    /// grade the wall no longer allows then becomes the easier neighbour instead of a refusal (<see cref="BoulderService.LoweredNote"/>).
    /// </para>
    /// </summary>
    Task<Boulder> ReviseBoulderAsync(
        Guid boulderId,
        List<BoulderHoldInput>? updatedHolds,
        string? name = null,
        string? grade = null,
        bool? kickboardFootholdsOn = null,
        bool? handsFollowFeet = null,
        string? footColorOnly = null,
        bool noMatch = false,
        IReadOnlyList<Guid>? setterUserIds = null,
        string? customRule = null,
        BoulderStyle? styles = null,
        BoulderHoldTypeChange? holdType = null,
        IReadOnlyList<string?>? lapGrades = null,
        bool filledInEarlier = false);

    /// <summary>
    /// Permanently removes a boulder. Only its creator, one of its setters, or an admin of its
    /// wall may do so; anybody else is refused with an <see cref="InvalidOperationException"/>.
    /// </summary>
    Task DeleteBoulderAsync(Guid boulderId);

    /// <summary>
    /// Moves a historic boulder, or a published one that is marked for review, into the archive
    /// (<see cref="BoulderArchiving"/>). Its creator, a setter or a wall admin may do so.
    /// </summary>
    Task ArchiveBoulderAsync(Guid boulderId);

    /// <summary>
    /// Brings a boulder back from the archive; its review mark stays. One whose holds an update took away meanwhile comes
    /// back historic, to be revised.
    /// </summary>
    Task UnarchiveBoulderAsync(Guid boulderId);

    /// <summary>
    /// Signs off a boulder marked for review as still right, without editing it: clears
    /// <see cref="Boulder.NeedsReview"/>. Same authority as a revision (creator, setter or wall admin); refused for a
    /// historic or archived boulder, which is brought back by a revision.
    /// </summary>
    Task ConfirmReviewAsync(Guid boulderId);

    Task<GradeProposal> ProposeGradeAsync(Guid boulderId, string proposedGrade);

    Task<GradeProposal?> GetActiveProposalAsync(Guid boulderId);

    /// <summary>
    /// Accepts the open proposal: the boulder takes its grade. With <paramref name="expectedGrade"/>, the grade the caller
    /// saw, a proposal changed in the meantime (a second propose updates it in place) is refused with
    /// <see cref="BoulderService.ProposalChangedMessage"/> instead of applying a grade nobody looked at.
    /// </summary>
    Task AcceptGradeProposalAsync(Guid proposalId, string? expectedGrade = null);

    Task RejectGradeProposalAsync(Guid proposalId);

    /// <summary>
    /// Whether the caller decides on the boulder's grade: a setter, the creator included; a wall admin only when no setter
    /// is left, and never on their own proposal.
    /// </summary>
    Task<bool> CanDecideGradeAsync(Guid boulderId);

    /// <summary>
    /// Whether the caller may give another grade: somebody who logged the boulder, as a vote, or a setter who did not create
    /// it, whose grade applies at once.
    /// </summary>
    Task<bool> CanProposeGradeAsync(Guid boulderId);
}
