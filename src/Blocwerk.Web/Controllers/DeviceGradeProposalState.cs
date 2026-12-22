// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>A boulder's grade proposal as the web boulder page shows it, with what the caller may do about it.</summary>
/// <param name="Proposal">The open proposal, or null.</param>
/// <param name="CanPropose">True for somebody who logged the boulder and did not set it, and for a setter who did not create it, whose grade applies at once.</param>
/// <param name="CanResolve">True for a setter of the boulder, its creator included; for a wall admin only when no setter is left, and only for a grade somebody else voted for (Accept and Reject).</param>
public sealed record DeviceGradeProposalState(DeviceGradeProposal? Proposal, bool CanPropose, bool CanResolve);
