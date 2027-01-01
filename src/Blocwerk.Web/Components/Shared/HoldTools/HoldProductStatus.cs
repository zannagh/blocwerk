// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.HoldProducts;

namespace Blocwerk.Web.Components.Shared.HoldTools;

/// <summary>The approval note the picker shows its reader (only a creator or app admin ever gets one).</summary>
public static class HoldProductStatus
{
    /// <summary>The note for <paramref name="product"/>, or null for an approved product with nothing waiting.</summary>
    /// <param name="product">The product, as the reader sees it.</param>
    /// <returns>The note, or null.</returns>
    public static string? Of(HoldProductView? product) => product switch
    {
        null => null,
        { Approval: HoldApproval.Waiting } => "Waiting for approval: until then other walls don't show its picture and link.",
        { Approval: HoldApproval.Rejected } => "Rejected: fix it and save to send it again.",
        { Proposal.Approval: HoldApproval.Waiting } => "Your change waits for approval.",
        { Proposal.Approval: HoldApproval.Rejected } => "Your last change was rejected; the approved version stays.",
        _ => null,
    };
}
