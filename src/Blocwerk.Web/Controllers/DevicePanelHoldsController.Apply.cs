// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Web.Controllers;

/// <summary>Saving a batch's steps.</summary>
public sealed partial class DevicePanelHoldsController
{
    /// <summary>
    /// The web's calls in the web's order, recording each step in <paramref name="done"/> as it lands. An update refused
    /// for a stale revision is recorded as stale, a hold with too long a name as refused, and the batch goes on.
    /// </summary>
    private async Task ApplyAsync(
        Guid wallId, Guid panelId, Guid userId, DevicePanelHoldBatchRequest body, IReadOnlyList<Guid> deleted, DevicePanelHoldBatchProgress done)
    {
        foreach (var hold in body.Added ?? [])
        {
            try
            {
                done.SavedIds[hold.ClientId] = await AddOnceAsync(wallId, panelId, userId, hold);
            }
            catch (HoldNameTooLongException refused)
            {
                done.Refused[hold.ClientId] = refused.Message;
            }
        }

        foreach (var hold in body.Updated ?? [])
        {
            // Its base is a new hold that was left out: without the base it would be saved as something else than was sent.
            if (hold is { Unstack: false, StackedOnHoldId: { } on } && done.Refused.ContainsKey(on))
            {
                done.Refused[hold.Id] = BaseRefused;
                continue;
            }

            try
            {
                await walls.UpdateHoldAsync(hold.Id, hold.ToEdit(done.SavedIds));
                done.Updated.Add(hold.Id);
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

        foreach (var holdId in body.MarkedChanged ?? [])
        {
            await walls.MarkHoldModifiedAsync(holdId);
            done.MarkedChanged.Add(holdId);
        }

        foreach (var holdId in deleted)
        {
            done.Retired.AddRange(await walls.DeleteHoldRetiringAsync(holdId));
            done.Deleted.Add(holdId);
        }
    }
}
