// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Components.Pages.Administration;

/// <summary>A waiting claim on a gym with what the app admin chose for it.</summary>
/// <param name="claim">The claim.</param>
public sealed class GymClaimEntry(GymClaimView claim)
{
    /// <summary>Gets or sets the claim as last read; what is chosen and typed stays.</summary>
    public GymClaimView Claim { get; set; } = claim;

    /// <summary>Gets or sets how an approval goes: the person joins the current admins (the default), or takes the gym over.</summary>
    public GymClaimApproval How { get; set; } = GymClaimApproval.AddAdmin;

    /// <summary>Gets or sets why it is declined.</summary>
    public string Reason { get; set; } = string.Empty;
}
