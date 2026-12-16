// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>
/// The signed-in person's block list. A block hides the blocked person's comments, beta videos and activity entries from
/// the blocker and skips the blocker in the pushes the blocked person causes; boulders they set, counts and the members
/// list stay. The blocked person is not told; the app admins are, through a report only they see.
/// </summary>
public interface IUserBlockService
{
    /// <summary>The people the caller blocked, newest first.</summary>
    Task<IReadOnlyList<BlockedPerson>> ListAsync(CancellationToken ct = default);

    /// <summary>Blocks <paramref name="userId"/>; blocking someone already blocked answers the existing block.</summary>
    /// <exception cref="UserFacingException">The caller names themselves.</exception>
    /// <exception cref="InvalidOperationException">"User not found": the caller shares no wall with them.</exception>
    /// <exception cref="KioskRestrictedException">A kiosk tablet; blocking needs the person's own account.</exception>
    Task<BlockedPerson> BlockAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Lifts the caller's block of <paramref name="userId"/>; lifting none is a no-op.</summary>
    /// <exception cref="KioskRestrictedException">A kiosk tablet.</exception>
    Task UnblockAsync(Guid userId, CancellationToken ct = default);
}
