// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// The approval of a shared product, and a change its creator proposed to an approved one. The approved version stays
/// live (name, link, picture) until an app admin approves the change; the proposal is shown only to its creator and app
/// admins.
/// </summary>
public partial class HoldProduct
{
    /// <summary>Whether the product itself is shared (see <see cref="HoldApproval"/>).</summary>
    public HoldApproval Approval { get; set; }

    /// <summary>The proposed change's state: null for none, waiting, or rejected (the creator sees it was turned down).</summary>
    public HoldApproval? ProposalApproval { get; set; }

    /// <summary>The proposed name.</summary>
    [MaxLength(NameMaxLength)]
    public string? ProposedName { get; set; }

    /// <summary>The proposed buy link (null proposes none).</summary>
    [MaxLength(BuyUrlMaxLength)]
    public string? ProposedBuyUrl { get; set; }

    /// <summary>The proposed picture, checked like <see cref="Image"/>; null proposes none.</summary>
    public byte[]? ProposedImage { get; set; }

    [MaxLength(32)]
    public string? ProposedImageContentType { get; set; }

    /// <summary>SHA-256 of <see cref="ProposedImage"/>, stamped on save.</summary>
    public byte[]? ProposedImageSha256 { get; set; }

    /// <summary>Starts a proposal from the live values, when none is open, so a change of one field keeps the others.</summary>
    public void OpenProposal()
    {
        if (ProposalApproval == HoldApproval.Waiting)
        {
            return;
        }

        (ProposedName, ProposedBuyUrl) = (Name, BuyUrl);
        (ProposedImage, ProposedImageContentType, ProposedImageSha256) = (Image, ImageContentType, ImageSha256);
        ProposalApproval = HoldApproval.Waiting;
    }

    /// <summary>Makes the waiting proposal the live product and closes it.</summary>
    public void ApplyProposal()
    {
        if (ProposalApproval != HoldApproval.Waiting)
        {
            return;
        }

        (Name, BuyUrl) = (ProposedName ?? Name, ProposedBuyUrl);
        (Image, ImageContentType, ImageSha256) = (ProposedImage, ProposedImageContentType, ProposedImageSha256);
        CloseProposal(null);
    }

    /// <summary>Drops the proposal's values, leaving its state (null when applied or withdrawn, rejected when turned down).</summary>
    /// <param name="state">The state left behind.</param>
    public void CloseProposal(HoldApproval? state)
    {
        (ProposedName, ProposedBuyUrl) = (null, null);
        (ProposedImage, ProposedImageContentType, ProposedImageSha256) = (null, null, null);
        ProposalApproval = state;
    }
}
