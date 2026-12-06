// <copyright file="RelocationNotAHoldTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// "It moved here" never carries an old hold onto a detection someone answered "not a hold": the accept is refused until
/// that answer is undone, and the hold stays unpaired.
/// </summary>
public class RelocationNotAHoldTests
{
    [Fact]
    public async Task AcceptingAMove_OntoADetectionAnsweredNotAHold_IsRefused_AndPairsNothing()
    {
        using var h = new WallTestHarness();
        var s = await RelocationScenario.SeedAsync(h);
        await s.BigUpdate().ResumeAsync(s.WallId);
        var suggestion = Assert.Single(await s.Sessions().GetRelocationSuggestionsAsync(s.WallId));
        await using (var db = h.CreateContext())
        {
            db.WallUpdateReviewAnswers.Add(new WallUpdateReviewAnswer
            {
                SessionId = s.SessionId, HoldId = suggestion.NewHoldId, Subject = ReviewSubject.NewHold, Answer = ReviewAnswer.NotAHold,
            });
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<UserFacingException>(() => s.Sessions().DecideRelocationAsync(s.WallId, suggestion.Id, RelocationDecision.Moved));

        await using var check = h.CreateContext();
        Assert.False(await check.WallUpdateHoldDecisions.AnyAsync(d => d.SessionId == s.SessionId && d.PairedHoldId == suggestion.NewHoldId));
        Assert.Equal(RelocationProposalStatus.Pending, (await check.WallUpdateRelocationProposals.SingleAsync(p => p.Id == suggestion.Id)).Status);
    }
}
