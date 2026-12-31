// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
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
    public HoldMounts Mounts { get; init; }

    public List<HoldSetMember>? SetMembers { get; init; }

    public List<HoldPrice>? Prices { get; init; }

    public Guid? CreatedOnWallId { get; init; }

    /// <summary>
    /// The view for <paramref name="viewer"/>: its creator and app admins see all of it; anyone else sees an approved
    /// product's approved version, and only the name of one that isn't approved, except on the wall it was added on while it waits.
    /// </summary>
    public HoldProductView ViewFor(HoldProductViewer viewer, Guid? wallId = null)
    {
        var all = viewer.SeesAllOf(CreatedByUserId);
        var proposal = all && ProposalApproval is { } state
            ? new HoldProductProposalView(state, ProposedName, ProposedBuyUrl, HoldProductQueries.Hex(ProposedImageSha256))
            : null;
        var view = new HoldProductView(Id, ManufacturerId, Manufacturer, Name, null, null, Approval, proposal);
        var shared = all || Approval == HoldApproval.Approved;
        var here = wallId is not null && wallId == CreatedOnWallId && Approval == HoldApproval.Waiting;
        return shared || here
            ? view with
            {
                BuyUrl = BuyUrl,
                ImageSha = shared ? HoldProductQueries.Hex(ImageSha256) : null,
                WallImageSha = wallId is null ? null : HoldProductQueries.Hex(ImageSha256),
                Mounts = Mounts,
                SetMembers = SetMembers ?? [],
                Prices = Prices ?? [],
            }
            : view;
    }
}
