// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>
/// Where an edit of a product lands. An app admin's goes live but never approves anything: a waiting product stays
/// waiting, so the creator's unreviewed picture and link are only ever shared through Approve in the queue. Its creator's
/// edit goes live on a product that isn't approved yet and sends it to the admins again (a fix after a rejection); on an
/// approved product it becomes a proposed change, and the approved version stays live until an app admin approves it.
/// </summary>
internal static class HoldProductEdits
{
    public static void Details(HoldProduct row, bool admin, string name, string? buyUrl)
    {
        if (Proposes(row, admin))
        {
            row.OpenProposal();
            (row.ProposedName, row.ProposedBuyUrl) = (name, buyUrl);
            return;
        }

        (row.Name, row.BuyUrl) = (name, buyUrl);
        Settle(row, admin);
    }

    public static void Picture(HoldProduct row, bool admin, byte[]? image, string? contentType)
    {
        // The hash columns are stamped on save (ContentHashColumn), as every served blob is.
        if (Proposes(row, admin))
        {
            row.OpenProposal();
            (row.ProposedImage, row.ProposedImageContentType) = (image, contentType);
            return;
        }

        (row.Image, row.ImageContentType) = (image, contentType);
        Settle(row, admin);
    }

    /// <summary>The approval a new manufacturer or product starts with.</summary>
    public static HoldApproval ForNew(bool admin) => admin ? HoldApproval.Approved : HoldApproval.Waiting;

    private static bool Proposes(HoldProduct row, bool admin) => !admin && row.Approval == HoldApproval.Approved;

    // An admin's edit leaves the approval as it is; the creator's sends a product that isn't approved back to the queue.
    private static void Settle(HoldProduct row, bool admin)
    {
        if (!admin)
        {
            row.Approval = HoldApproval.Waiting;
        }
    }
}
