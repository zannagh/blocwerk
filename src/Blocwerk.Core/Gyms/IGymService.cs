// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// Public gyms: any account adds a few, app admins any number; its admins maintain it, and everybody reads the others (who else runs a gym is
/// invited: <see cref="IGymInvitationService"/>). App admins hand a gym over, hide it or delete it. Every write, and
/// the maintainers' list, refuses a caller who is not signed in or is suspended with
/// <see cref="UnauthorizedAccessException"/>. The reads (one gym, the list,
/// the search, a gym's walls) are public data while the installation's public walls are switched on: nobody signed in
/// reads what is not hidden and, of the walls, the public ones, and a suspended or deleted account reads exactly that,
/// as nobody, never through its own roles. With public walls switched off both are refused. A gym the caller cannot
/// read is "Gym not found".
/// </summary>
public interface IGymService
{
    /// <summary>Whether the caller may add a gym now: below <see cref="GymCreationOptions.MaxPerUser"/>, or an app admin.</summary>
    Task<bool> MayAddAsync(CancellationToken ct = default);

    /// <summary>Adds a gym; the caller becomes its owner and an admin.</summary>
    /// <exception cref="GymLimitException">The account runs as many gyms as it may add.</exception>
    /// <exception cref="GymTwinException">A gym of this name is listed in this town (<see cref="GymDraft.AddAnyway"/>).</exception>
    Task<GymView> CreateAsync(GymDraft draft, CancellationToken ct = default);

    /// <summary>One gym, or null when it does not exist or is hidden from the caller.</summary>
    Task<GymView?> GetAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>
    /// The gyms the caller holds a role in, by name, hidden ones included: a maintainer keeps the way to a gym that is in
    /// no list and no search. Empty for nobody signed in.
    /// </summary>
    Task<IReadOnlyList<GymView>> MineAsync(CancellationToken ct = default);

    /// <summary>
    /// The gyms the caller climbed in, the one of their latest climb first, at most <paramref name="limit"/>: by their own
    /// climbs alone, logged by grade, on a boulder there or imported from TopLogger. Never a hidden gym, for its maintainers
    /// either: no session starts there. Empty for nobody signed in.
    /// </summary>
    Task<IReadOnlyList<GymView>> ClimbedInAsync(int limit, CancellationToken ct = default);

    /// <summary>One page of the gyms that are not hidden, by name.</summary>
    Task<GymPage> ListAsync(int page, int limit, CancellationToken ct = default);

    /// <summary>The duplicate check: gyms whose name contains <paramref name="name"/> and, when given, whose address contains <paramref name="town"/>.</summary>
    Task<IReadOnlyList<GymView>> SearchAsync(string? name, string? town, CancellationToken ct = default);

    /// <summary>Changes a gym; its admins only.</summary>
    Task<GymView> UpdateAsync(Guid gymId, GymDraft draft, CancellationToken ct = default);

    /// <summary>
    /// Lets climbers add boulders to the gym's sections, change their own and mark any as gone, or leaves that to the gym's people
    /// again. Admins of the gym only, not an app admin; with an audit entry.
    /// </summary>
    Task SetClimbersAddBouldersAsync(Guid gymId, bool allowed, CancellationToken ct = default);

    /// <summary>
    /// "Only our own runners" for every wall of the gym (<see cref="Entities.Wall.OnlyOwnRunners"/>). Admins of the gym or an
    /// app admin; with an audit entry.
    /// </summary>
    Task SetOnlyOwnRunnersAsync(Guid gymId, bool only, CancellationToken ct = default);

    /// <summary>The gym's walls the caller may read: all for its maintainers, otherwise the public ones and those they are a member of.</summary>
    Task<IReadOnlyList<GymWallView>> WallsAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>The gym's admins and moderators; for them only.</summary>
    Task<IReadOnlyList<GymMemberView>> MembersAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>
    /// Changes the role of somebody who maintains the gym already; admins only, never for the owner. Nobody new is named
    /// here (<see cref="IGymInvitationService"/>).
    /// </summary>
    Task SetMemberAsync(Guid gymId, Guid userId, GymRole role, CancellationToken ct = default);

    /// <summary>Takes a person's role away; admins, or the person themselves. The owner cannot be removed.</summary>
    Task RemoveMemberAsync(Guid gymId, Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Hands the gym to <paramref name="newOwnerId"/>, with an audit entry; app admins only. The former owner stays an admin,
    /// unless <paramref name="alone"/>: then everybody else loses their role, each with an entry that keeps it, and the open
    /// invitations are gone. With <paramref name="demoteOthers"/> the other admins become moderators instead, in the same transaction. Walls stay with their owners, and what anybody added stays.
    /// </summary>
    Task<GymHandOverOutcome> HandOverAsync(Guid gymId, Guid newOwnerId, bool alone = false, CancellationToken ct = default, bool demoteOthers = false);

    /// <summary>Hides the gym or shows it again, with an audit entry; app admins only.</summary>
    Task SetHiddenAsync(Guid gymId, bool hidden, CancellationToken ct = default);

    /// <summary>
    /// "Looks fine" for a newly opened gym; app admins only, once: it then waits for no other administrator.
    /// </summary>
    Task MarkLookedAtAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>Hides a newly opened gym and marks it looked at, together; refused when somebody else was first.</summary>
    /// <param name="gymId">The gym.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when it is hidden.</returns>
    Task HideNewAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>What deleting the gym for good would touch. App admins only.</summary>
    Task<GymRemovalPreview> PreviewDeleteAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>
    /// Deletes a hidden gym for good: its maps, photos, holds, comments, votes, videos, roles and the rest. Climbers keep
    /// what they logged, with the names of the boulders, sections and gym unless <paramref name="removeNames"/>. Its walls
    /// with photos leave it and stay their owners'. App admins only; it can't be undone.
    /// </summary>
    /// <exception cref="Services.UserFacingException">The gym is not hidden, or <paramref name="typedName"/> is not its name.</exception>
    Task DeleteAsync(Guid gymId, string typedName, CancellationToken ct = default, bool removeNames = false);
}
