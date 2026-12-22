// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>
/// Tells the members of a public wall once that visitors can read what they write from now on, and once more when another
/// wall of theirs is made public or they join another public wall.
/// </summary>
public interface IPublicWallNoticeService
{
    /// <summary>The notice for the signed-in person, or null when there is nothing to tell them.</summary>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The notice, or null: signed out, on a kiosk, in no public wall, or told before.</returns>
    Task<PublicWallNotice?> CurrentAsync(CancellationToken ct = default);

    /// <summary>The person has read it.</summary>
    /// <param name="notice">The notice they closed.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>When stored.</returns>
    Task CloseAsync(PublicWallNotice notice, CancellationToken ct = default);
}
