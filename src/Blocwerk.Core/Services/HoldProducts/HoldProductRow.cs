// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>A product as read for its views: everything, before <see cref="ViewFor"/> leaves out what a reader may not see.</summary>
internal sealed record HoldProductRow(
    Guid Id,
    Guid ManufacturerId,
    string Manufacturer,
    string Name,
    string? BuyUrl,
    byte[]? ImageSha256,
    HoldApproval Approval,
    Guid? CreatedByUserId,
    HoldApproval? ProposalApproval,
    string? ProposedName,
    string? ProposedBuyUrl,
    byte[]? ProposedImageSha256)
{
    /// <summary>
    /// The view for <paramref name="viewer"/>: its creator and app admins see all of it; anyone else sees an approved
    /// product's approved version, and only the name of one that isn't approved.
    /// </summary>
    public HoldProductView ViewFor(HoldProductViewer viewer)
    {
        if (viewer.SeesAllOf(CreatedByUserId))
        {
            var proposal = ProposalApproval is { } state
                ? new HoldProductProposalView(state, ProposedName, ProposedBuyUrl, HoldProductQueries.Hex(ProposedImageSha256))
                : null;
            return new HoldProductView(Id, ManufacturerId, Manufacturer, Name, BuyUrl, HoldProductQueries.Hex(ImageSha256), Approval, proposal);
        }

        return Approval == HoldApproval.Approved
            ? new HoldProductView(Id, ManufacturerId, Manufacturer, Name, BuyUrl, HoldProductQueries.Hex(ImageSha256))
            : new HoldProductView(Id, ManufacturerId, Manufacturer, Name, null, null, Approval);
    }
}
