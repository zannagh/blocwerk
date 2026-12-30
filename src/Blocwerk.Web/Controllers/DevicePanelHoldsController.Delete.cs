// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.DeviceWrites;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>Which holds a batch's deletions name.</summary>
public sealed partial class DevicePanelHoldsController
{
    /// <summary>
    /// The holds to delete, each with the ids it was named by. A hold the app added and never learned the id of (the
    /// answer was lost) is named by the app's own id for it, its <c>clientId</c>. An id that no hold has any more is
    /// done (the first send of this batch deleted it). Refused while the add of a named hold is still being saved, and
    /// for an id that is still a hold, of another panel or wall or an older photo: not this panel's to delete.
    /// </summary>
    private async Task<(ILookup<Guid, Guid> Deletions, IActionResult? Refused)> DeletionsAsync(
        Guid panelId, IReadOnlyList<Guid> sent, IReadOnlySet<Guid> live, CancellationToken ct)
    {
        var userId = (await currentUser.GetCurrentUserAsync()).Id;
        var others = sent.Where(id => !live.Contains(id)).ToList();
        var added = await receipts.FindAsync(userId, others, ReceiptKind, panelId, ct);
        var deletions = sent.ToLookup(id => added.GetValueOrDefault(id) ?? id);
        if (added.Values.Any(saved => saved is null))
        {
            return (deletions, Conflict(new DevicePanelHoldBatchFailed(StillSaving, new DevicePanelHoldBatchProgress())));
        }

        var gone = deletions.Select(d => d.Key).Where(id => !live.Contains(id)).ToList();
        return await StillAHoldAsync(gone, ct)
            ? (deletions, BadRequest(new ApiErrorResponse(NotThisPanels)))
            : (deletions, null);
    }

    /// <summary>Deletes each of the panel's named holds once; the answer lists it by the ids it was sent as.</summary>
    private async Task DeleteAllAsync(ILookup<Guid, Guid> deletions, IReadOnlySet<Guid> live, DevicePanelHoldBatchProgress done)
    {
        foreach (var named in deletions.Where(d => live.Contains(d.Key)))
        {
            done.Retired.AddRange(await walls.DeleteHoldRetiringAsync(named.Key));
            done.Deleted.AddRange(named);
        }
    }
}
