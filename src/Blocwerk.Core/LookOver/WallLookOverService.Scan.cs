// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.LookOver;

/// <summary>What is special about a scan update's open question (<see cref="LookOverFindingKind.ScanUnsure"/>).</summary>
public sealed partial class WallLookOverService
{
    /// <summary>The refusal of a second old hold for one new hold.</summary>
    public const string AlreadyGiven = "Another old hold was already linked to this new hold. Undo that first if it is wrong.";

    /// <summary>The new hold is nobody's yet: no update linked an old hold to it, and no answer here did.</summary>
    private static async Task EnsureNotGivenAsync(BlocwerkDbContext db, WallLookOverFinding finding, Guid targetId, CancellationToken ct)
    {
        if (finding.Kind != LookOverFindingKind.ScanUnsure)
        {
            return;
        }

        var linked = await db.HoldGenerationLinks.AnyAsync(l => l.NewHoldId == targetId && l.ToGeneration == finding.Generation, ct);
        var answered = await db.WallLookOverFindings.AnyAsync(
            f => f.WallId == finding.WallId && f.Id != finding.Id && f.Generation == finding.Generation && f.OtherHoldId == targetId
                && (f.Answer == LookOverAnswer.UseNewHold || f.Answer == LookOverAnswer.Reassign),
            ct);
        if (linked || answered)
        {
            throw new UserFacingException(AlreadyGiven);
        }
    }
}
