// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Web.Components.Shared.HoldTools;

namespace Blocwerk.Web.Controllers;

/// <summary>Saving a batch's steps.</summary>
public sealed partial class DevicePanelHoldsController
{
    /// <summary>
    /// The web's calls in the web's order, recording each step in <paramref name="done"/> as it lands. An update refused
    /// for a stale revision is recorded as stale, a hold with too long a name as refused, and the batch goes on.
    /// </summary>
    private async Task ApplyAsync(
        Guid wallId, Guid panelId, Guid userId, DevicePanelHoldBatchRequest body, IReadOnlySet<Guid> live, DevicePanelHoldBatchProgress done)
    {
        await AddAllAsync(wallId, panelId, userId, body.Added ?? [], live, done);
        var lapsed = new HashSet<Guid>();
        foreach (var hold in body.Updated ?? [])
        {
            // Its base is a new hold that was left out: without the base it would be saved as something else than was sent.
            if (hold is { Unstack: false, StackedOnHoldId: { } on } && done.Refused.ContainsKey(on))
            {
                done.Refused[hold.Id] = BaseRefused;
                continue;
            }

            // As for an added hold; the service's own refusal would stop the batch here.
            if (DevicePanelHoldAdd.DirectionProblem(hold.Pull, hold.Squeeze) is { } direction)
            {
                done.Refused[hold.Id] = direction;
                continue;
            }

            try
            {
                var saved = await walls.UpdateHoldAsync(hold.Id, hold.ToEdit(done.SavedIds));
                done.Updated.Add(hold.Id);
                done.Products[hold.Id] = saved.HoldProductId;
                if (hold.PullWasSuggested && !HoldPullSuggestion.SameWay(saved.GetPull(), hold.Pull))
                {
                    lapsed.Add(hold.Id);
                }
            }
            catch (HoldNameTooLongException refused)
            {
                done.Refused[hold.Id] = refused.Message;
            }
            catch (HoldRevisionConflictException stale)
            {
                logger.LogInformation(
                    "Hold {HoldId} not updated: edited on revision {Expected}, now {Current}", stale.HoldId, stale.Expected, stale.Current);
                done.Stale.Add(hold.Id);
            }
        }

        await MarkAsync(body, lapsed, done);
    }

    // A set name or a mount sent on its own is about the product the hold had: it goes back with them.
    private static Guid? ProductToKeep(DevicePanelHoldUpdate sent, DevicePanelHoldBatchProgress done) =>
        sent.ProductId ?? (sent.SetMemberId is not null || sent.Mount is { Count: > 0 } ? done.Products.GetValueOrDefault(sent.Id) : null);

    /// <summary>
    /// "Mark changed", then "Mark unchanged". The first mark forgets the pull, squeeze and product, so what a written
    /// update of this batch sent for the hold is written again; not a kept suggestion that had <paramref name="lapsed"/>.
    /// </summary>
    private async Task MarkAsync(DevicePanelHoldBatchRequest body, HashSet<Guid> lapsed, DevicePanelHoldBatchProgress done)
    {
        foreach (var holdId in body.MarkedChanged ?? [])
        {
            await walls.MarkHoldModifiedAsync(holdId);
            done.MarkedChanged.Add(holdId);
            if (done.Updated.Contains(holdId) && body.Updated!.First(u => u.Id == holdId) is var sent
                && HoldEditAfterChange.Of(
                    lapsed.Contains(holdId) ? null : sent.Pull, ProductToKeep(sent, done), sent.Squeeze, sent.SetMemberId, HoldMountNames.Parse(sent.Mount),
                    sent.Turn, sent.ForHand, sent.UseWallArrow)
                    is { } again)
            {
                await walls.UpdateHoldAsync(holdId, again);
            }
        }

        foreach (var holdId in body.MarkedUnchanged ?? [])
        {
            done.RestoredBoulders += await walls.RestoreBouldersForUnchangedHoldAsync(holdId);
            done.MarkedUnchanged.Add(holdId);
        }
    }
}
