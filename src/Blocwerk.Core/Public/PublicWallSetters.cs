// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>
/// The setters as a visitor link or a share link shows them on a public wall: by name who shares their info, "a setter"
/// for everybody else, as on the public page. Otherwise a link beside the public page would tell who its made-up names are.
/// On a private wall a link names the setters, and the tablet in the gym always does.
/// </summary>
public static class PublicWallSetters
{
    /// <summary>Whether a read without a viewer goes to somebody who came by a link, on a public wall.</summary>
    /// <param name="db">The context of the read.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="kiosk">Tells a visitor from the tablet.</param>
    /// <param name="shareLink">Whether a share link opened the read.</param>
    /// <returns>True when only people who share may be named.</returns>
    public static async Task<bool> ApplyAsync(BlocwerkDbContext db, Guid wallId, IKioskContext? kiosk, bool shareLink) =>
        (shareLink || KioskViewing.IsVisitor(kiosk)) && await PublicWalls.IsFlaggedAsync(db, wallId);

    /// <summary>Replaces the setters of <paramref name="boulders"/> who may not be named. The rows are for showing only.</summary>
    /// <param name="db">An ordinary context.</param>
    /// <param name="wallId">The wall of the boulders.</param>
    /// <param name="boulders">The boulders, with the people loaded that will be shown.</param>
    /// <returns>A task that completes with the change.</returns>
    public static async Task MaskAsync(BlocwerkDbContext db, Guid wallId, IReadOnlyCollection<Boulder> boulders)
    {
        var people = boulders.Select(b => b.CreatedByUserId).Concat(boulders.SelectMany(b => b.Setters).Select(s => s.UserId)).ToHashSet();
        var named = await PublicSetterCredits.SharingAsync(db, wallId, people, default);
        foreach (var boulder in boulders)
        {
            boulder.CreatedBy = Shown(boulder.CreatedBy, boulder.CreatedByUserId, named);
            boulder.CreatedByUserId = boulder.CreatedBy.Id;

            // All who are not named together are one "a setter": how many they are is not told.
            var setters = boulder.Setters.ToList();
            var kept = setters.Where(s => named.Contains(s.UserId)).ToList();
            if (kept.Count < setters.Count)
            {
                kept.Add(new BoulderSetter { BoulderId = boulder.Id, UserId = Guid.Empty, User = Nobody() });
            }

            boulder.Setters = kept;
        }
    }

    /// <summary>The person as such a visitor may read them: themselves, or "a setter" without id, picture or name.</summary>
    /// <param name="user">The person.</param>
    /// <param name="userId">Their id.</param>
    /// <param name="named">Who shares their info.</param>
    /// <returns>The person or a stand-in.</returns>
    public static User Shown(User user, Guid userId, IReadOnlySet<Guid> named) => named.Contains(userId) ? user : Nobody();

    private static User Nobody() => new() { Id = Guid.Empty, Identifier = string.Empty, DisplayName = DocumentAudiences.PublicByline };
}
