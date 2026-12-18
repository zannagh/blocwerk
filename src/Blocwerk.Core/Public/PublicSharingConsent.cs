// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Core.Public;

/// <summary>
/// The one reader of <see cref="User.SharesInfoOnPublicWalls"/>: whether a visitor of a public wall may be shown a person
/// as themselves. The account's switch is necessary and not enough: an account on the hidden list, an erased account and
/// the Ghost are never shared, whatever the switch says. Nothing shows people to visitors yet; the code that will asks here.
/// </summary>
public static class PublicSharingConsent
{
    /// <summary>True when <paramref name="user"/> may be shown to visitors of a public wall.</summary>
    /// <param name="user">The person; null is nobody.</param>
    /// <param name="listedAsHidden">True when the account is on the instance's hidden list (<c>IsListedAsHidden</c>), whoever asks.</param>
    /// <returns>Whether the person agreed and nothing stronger hides them.</returns>
    public static bool Shares(User? user, bool listedAsHidden) =>
        user is { SharesInfoOnPublicWalls: true, IsDeleted: false }
        && !listedAsHidden
        && !GhostUser.Is(user.Id);
}
