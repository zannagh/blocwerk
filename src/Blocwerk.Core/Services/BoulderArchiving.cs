// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services;

/// <summary>
/// Which boulders can go to the archive by hand. The one rule for the service, the boulder page's Archive button and the
/// companion app's, so the button never stands where the service would refuse.
/// </summary>
public static class BoulderArchiving
{
    /// <summary>The refusal for every other boulder.</summary>
    public const string RefusedMessage = "Only a historic boulder, or a published one that is marked for review, can be archived";

    /// <summary>A historic boulder, or a published one the last update left for review.</summary>
    /// <param name="boulder">The boulder.</param>
    /// <returns>Whether somebody who may manage it can archive it.</returns>
    public static bool Allows(Boulder boulder) => Allows(boulder.IsHistoric, boulder.NeedsReview, boulder.IsDraft);

    /// <inheritdoc cref="Allows(Boulder)"/>
    /// <param name="isHistoric">The boulder is historic.</param>
    /// <param name="needsReview">The boulder is marked for review.</param>
    /// <param name="isDraft">The boulder is a draft.</param>
    public static bool Allows(bool isHistoric, bool needsReview, bool isDraft) => isHistoric || (needsReview && !isDraft);
}
