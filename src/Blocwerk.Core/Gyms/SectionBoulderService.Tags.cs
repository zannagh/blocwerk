// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>Styles and hold types: the gym's word in the form, and what the reader of a boulder's page may say.</summary>
public sealed partial class SectionBoulderService
{
    /// <summary>The refusal of another style or hold type in the form by somebody who does not run the gym.</summary>
    public const string TagsAreTheGymsMessage = "The gym's people name the styles here. You can say what it is like once you logged it.";

    // Without them in the input the boulder keeps its own: a client that does not know them takes none away.
    private static void Name(Boulder boulder, SectionBoulderInput input, bool runs)
    {
        var styles = input.Styles ?? boulder.Styles;
        var holdTypes = input.HoldTypes ?? boulder.HoldTypes;
        if (styles == boulder.Styles && holdTypes == boulder.HoldTypes)
        {
            return;
        }

        if (!runs)
        {
            throw new UserFacingException(TagsAreTheGymsMessage);
        }

        new SectionStyleChoice(styles, holdTypes).EnsureKnown();
        (boulder.Styles, boulder.HoldTypes) = (styles, holdTypes);
    }

    private static async Task<SectionBoulderView> TaggedAsync(BlocwerkDbContext db, Boulder boulder, Guid gymId, CancellationToken ct) =>
        View(boulder, (await StyleVoteQuery.TagsAsync(db, [boulder], ct))[boulder.Id], await SectionGrading.LoadAsync(db, gymId, ct));

    private static async Task<SectionStyleChoice?> OwnStylesAsync(BlocwerkDbContext db, Guid boulderId, Guid userId, CancellationToken ct) =>
        await db.BoulderStyleVotes.IgnoreQueryFilters()
            .Where(v => v.BoulderId == boulderId && v.UserId == userId)
            .Select(v => new SectionStyleChoice(v.Styles, v.HoldTypes))
            .FirstOrDefaultAsync(ct);

    private static async Task<bool> HasSaySoAsync(BlocwerkDbContext db, Boulder boulder, Guid userId, CancellationToken ct) =>
        !boulder.IsArchived && boulder.TakenDown is null
        && (boulder.CreatedByUserId == userId || await db.Attempts.AnyAsync(a => a.BoulderId == boulder.Id && a.UserId == userId, ct));
}
