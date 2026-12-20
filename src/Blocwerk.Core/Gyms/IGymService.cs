// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// Public gyms: any signed-in, unsuspended person adds one and maintains it, names admins and moderators, and reads the
/// others. App admins hand a gym over, hide it or delete it. Every call refuses a suspended caller with
/// <see cref="UnauthorizedAccessException"/>, and every write one who is not signed in. The four reads (one gym, the
/// list, the search, a gym's walls) also answer nobody signed in while the installation's public walls are switched
/// on: what is not hidden, and of the walls the public ones. A gym the caller cannot read is "Gym not found".
/// </summary>
public interface IGymService
{
    /// <summary>Adds a gym; the caller becomes its owner and an admin.</summary>
    Task<GymView> CreateAsync(GymDraft draft, CancellationToken ct = default);

    /// <summary>One gym, or null when it does not exist or is hidden from the caller.</summary>
    Task<GymView?> GetAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>One page of the gyms that are not hidden, by name.</summary>
    Task<GymPage> ListAsync(int page, int limit, CancellationToken ct = default);

    /// <summary>The duplicate check: gyms whose name contains <paramref name="name"/> and, when given, whose address contains <paramref name="town"/>.</summary>
    Task<IReadOnlyList<GymView>> SearchAsync(string? name, string? town, CancellationToken ct = default);

    /// <summary>Changes a gym; its admins only.</summary>
    Task<GymView> UpdateAsync(Guid gymId, GymDraft draft, CancellationToken ct = default);

    /// <summary>The gym's walls the caller may read: all for its maintainers, otherwise the public ones and those they are a member of.</summary>
    Task<IReadOnlyList<GymWallView>> WallsAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>The gym's admins and moderators; for them only.</summary>
    Task<IReadOnlyList<GymMemberView>> MembersAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>Makes a person an admin or a moderator, or changes their role; admins only, never for the owner.</summary>
    Task SetMemberAsync(Guid gymId, Guid userId, GymRole role, CancellationToken ct = default);

    /// <summary>Takes a person's role away; admins, or the person themselves. The owner cannot be removed.</summary>
    Task RemoveMemberAsync(Guid gymId, Guid userId, CancellationToken ct = default);

    /// <summary>Hands the gym to <paramref name="newOwnerId"/>, with an audit entry; app admins only. The former owner stays an admin.</summary>
    Task HandOverAsync(Guid gymId, Guid newOwnerId, CancellationToken ct = default);

    /// <summary>Hides the gym or shows it again, with an audit entry; app admins only.</summary>
    Task SetHiddenAsync(Guid gymId, bool hidden, CancellationToken ct = default);

    /// <summary>Deletes the gym; app admins only. Its walls stay with their owners as home walls.</summary>
    Task DeleteAsync(Guid gymId, CancellationToken ct = default);
}
