// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.DeviceWrites;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The web boulder page's actions for the companion app, through <see cref="IBoulderService"/>: publish a draft, archive
/// and restore a historic boulder, sign off a boulder marked for review, the grade proposal (read, propose, accept,
/// reject) and the variant links (Mark Variant: the parent, or the list of variants). The service's one authority rule
/// applies as on the web: the creator, a setter or a wall admin publishes, archives, signs off and links variants; the
/// setters alone resolve proposals (a wall admin when none is left). A proposal is a grade vote
/// (<see cref="DeviceGradeVotesController"/>) as apps from before the votes know it.
/// </summary>
/// <remarks>
/// A linked device key only, never cached. A wall the caller is not a member of, an unknown boulder and a boulder of
/// another wall answer 404. Refusals are <c>{ message }</c>. Publish, archive, the sign-off and the links are absolute,
/// so a retry sets the same state again. A proposal may carry a <c>clientRequestId</c>: a queued proposal retried after a newer one
/// would otherwise put its older grade back. An accept names the grade the caller saw, so it never applies a proposal
/// that changed meanwhile.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceBoulderActionsController : ControllerBase
{
    /// <summary>The most variants one call may link.</summary>
    public const int MaxVariants = 100;

    /// <summary>The receipt kind of a grade proposal.</summary>
    public const string ProposalKind = "grade.proposal";

    private readonly IDbContextFactory<BlocwerkDbContext> contexts;
    private readonly ICurrentUserService currentUser;
    private readonly IBoulderService boulders;
    private readonly DeviceWriteReceiptService receipts;

    public DeviceBoulderActionsController(
        IDbContextFactory<BlocwerkDbContext> contexts,
        ICurrentUserService currentUser,
        IBoulderService boulders,
        DeviceWriteReceiptService receipts)
    {
        this.contexts = contexts;
        this.currentUser = currentUser;
        this.boulders = boulders;
        this.receipts = receipts;
    }

    /// <summary>Publishes a draft; publishing a published boulder is a no-op.</summary>
    [HttpPost("publish")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceSavedBoulder>(StatusCodes.Status200OK)]
    public Task<IActionResult> Publish(Guid wallId, Guid boulderId, CancellationToken ct) =>
        RunAsync(wallId, boulderId, ct, async _ => Ok(OfflineBouldersController.Canonical(await boulders.PublishBoulderAsync(boulderId))));

    /// <summary>Moves a historic boulder, or a published one marked for review, into the archive; any other is a 409.</summary>
    [HttpPost("archive")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceBoulderArchived>(StatusCodes.Status200OK)]
    public Task<IActionResult> Archive(Guid wallId, Guid boulderId, CancellationToken ct) =>
        RunAsync(wallId, boulderId, ct, async _ =>
        {
            await boulders.ArchiveBoulderAsync(boulderId);
            return Ok(new DeviceBoulderArchived(boulderId, true));
        });

    /// <summary>Restores a boulder from the archive.</summary>
    [HttpPost("unarchive")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceBoulderArchived>(StatusCodes.Status200OK)]
    public Task<IActionResult> Unarchive(Guid wallId, Guid boulderId, CancellationToken ct) =>
        RunAsync(wallId, boulderId, ct, async _ =>
        {
            await boulders.UnarchiveBoulderAsync(boulderId);
            return Ok(new DeviceBoulderArchived(boulderId, false));
        });

    /// <summary>
    /// Signs off a boulder marked for review ("Confirm, it still works"): the mark is cleared and the holds stay. A boulder
    /// that is not marked answers the same; a historic or archived one is a 409 (it is revised onto the current holds).
    /// </summary>
    [HttpPost("confirm-review")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceBoulderReview>(StatusCodes.Status200OK)]
    public Task<IActionResult> ConfirmReview(Guid wallId, Guid boulderId, CancellationToken ct) =>
        RunAsync(wallId, boulderId, ct, async _ =>
        {
            await boulders.ConfirmReviewAsync(boulderId);
            return Ok(new DeviceBoulderReview(boulderId, false));
        });

    /// <summary>The open grade proposal, and whether the caller may propose or resolve one.</summary>
    [HttpGet("grade-proposal")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceGradeProposalState>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetProposal(Guid wallId, Guid boulderId, CancellationToken ct) =>
        RunAsync(wallId, boulderId, ct, async ctx => Ok(await StateAsync(ctx)));

    /// <summary>Proposes a different grade; a second proposal replaces the open one.</summary>
    [HttpPost("grade-proposal")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGradeProposalState>(StatusCodes.Status200OK)]
    public Task<IActionResult> Propose(Guid wallId, Guid boulderId, [FromBody] DeviceBoulderActionRequests request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Grade) || GradeScale.IsFont(request.Grade.Trim()) is null)
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, "grade must be a Font or V grade."));
        }

        if (request.ClientRequestId == Guid.Empty)
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, ClientRequestIds.EmptyMessage));
        }

        return RunAsync(wallId, boulderId, ct, async ctx =>
        {
            var claim = await receipts.ClaimAsync(ctx.Caller.UserId, request.ClientRequestId, ProposalKind, boulderId, ct);
            if (claim.State == DeviceWriteClaimState.Replay)
            {
                return Ok(await StateAsync(ctx));
            }

            if (claim.State != DeviceWriteClaimState.Fresh)
            {
                return DeviceWallRefusal.Refused(
                    claim.State == DeviceWriteClaimState.InFlight ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest,
                    claim.State == DeviceWriteClaimState.InFlight ? "The same proposal is still being saved." : "clientRequestId was already used for another write.");
            }

            try
            {
                var proposal = await boulders.ProposeGradeAsync(boulderId, request.Grade.Trim());
                await receipts.CompleteAsync(ctx.Caller.UserId, request.ClientRequestId, proposal.Id, ct);
            }
            catch
            {
                await receipts.ReleaseAsync(ctx.Caller.UserId, request.ClientRequestId);
                throw;
            }

            return Ok(await StateAsync(ctx));
        });
    }

    /// <summary>
    /// Accepts the open proposal: the boulder takes its grade. <c>expectedGrade</c> is the grade the caller saw; a proposal
    /// that changed meanwhile is a 409.
    /// </summary>
    [HttpPost("grade-proposal/{proposalId:guid}/accept")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGradeProposalState>(StatusCodes.Status200OK)]
    public Task<IActionResult> Accept(Guid wallId, Guid boulderId, Guid proposalId, [FromBody] DeviceBoulderActionRequests request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.ExpectedGrade))
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, "expectedGrade is required."));
        }

        return ResolveAsync(wallId, boulderId, proposalId, ct, () => boulders.AcceptGradeProposalAsync(proposalId, request.ExpectedGrade.Trim()));
    }

    /// <summary>Rejects the open proposal.</summary>
    [HttpPost("grade-proposal/{proposalId:guid}/reject")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGradeProposalState>(StatusCodes.Status200OK)]
    public Task<IActionResult> Reject(Guid wallId, Guid boulderId, Guid proposalId, CancellationToken ct) =>
        ResolveAsync(wallId, boulderId, proposalId, ct, () => boulders.RejectGradeProposalAsync(proposalId));

    /// <summary>Makes the boulder a variant of <c>parentId</c>, or no variant with null.</summary>
    [HttpPut("parent")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceBoulderLinks>(StatusCodes.Status200OK)]
    public Task<IActionResult> SetParent(Guid wallId, Guid boulderId, [FromBody] DeviceBoulderActionRequests request, CancellationToken ct) =>
        RunAsync(wallId, boulderId, ct, async _ =>
        {
            await boulders.SetParentAsync(boulderId, request.ParentId, ct);
            return Ok(await LinksAsync(boulderId, ct));
        });

    /// <summary>Sets the boulders that are variants of this one (the list replaces the stored one).</summary>
    [HttpPut("variants")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceBoulderLinks>(StatusCodes.Status200OK)]
    public Task<IActionResult> SetVariants(Guid wallId, Guid boulderId, [FromBody] DeviceBoulderActionRequests request, CancellationToken ct)
    {
        var ids = request.VariantIds ?? [];
        if (ids.Count > MaxVariants || ids.Distinct().Count() != ids.Count || ids.Contains(Guid.Empty))
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(
                StatusCodes.Status400BadRequest, $"variantIds must be at most {MaxVariants} distinct boulder ids."));
        }

        return RunAsync(wallId, boulderId, ct, async _ =>
        {
            await boulders.SetVariantsAsync(boulderId, ids, ct);
            return Ok(await LinksAsync(boulderId, ct));
        });
    }

    private Task<IActionResult> ResolveAsync(Guid wallId, Guid boulderId, Guid proposalId, CancellationToken ct, Func<Task> resolve) =>
        RunAsync(wallId, boulderId, ct, async ctx =>
        {
            // Any vote's id on this boulder will do: which grade the caller saw is what decides, and it is checked.
            await using var db = await contexts.CreateDbContextAsync(ct);
            if (!await db.GradeVotes.AnyAsync(v => v.Id == proposalId && v.BoulderId == boulderId, ct))
            {
                return DeviceWallRefusal.Refused(StatusCodes.Status404NotFound, "Proposal not found");
            }

            await resolve();
            return Ok(await StateAsync(ctx));
        });

    // The links as stored after the save: the boulder's parent, and the boulders that are its variants.
    private async Task<DeviceBoulderLinks> LinksAsync(Guid boulderId, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var parentId = await db.Boulders.AsNoTracking().Where(b => b.Id == boulderId).Select(b => b.ParentBoulderId).FirstOrDefaultAsync(ct);
        var variants = await db.Boulders.AsNoTracking().Where(b => b.ParentBoulderId == boulderId).Select(b => b.Id).ToListAsync(ct);
        return new DeviceBoulderLinks(boulderId, parentId, variants.Order().ToList());
    }

    private async Task<DeviceGradeProposalState> StateAsync(DeviceBoulderContext ctx)
    {
        var open = await boulders.GetActiveProposalAsync(ctx.Boulder.Id);
        var proposal = open is null
            ? null
            : new DeviceGradeProposal(open.Id, open.ProposedGrade, open.ProposedByUserId, open.ProposedBy?.Name ?? "Unknown", open.CreatedAt);
        return new DeviceGradeProposalState(
            proposal, await boulders.CanProposeGradeAsync(ctx.Boulder.Id), await boulders.CanDecideGradeAsync(ctx.Boulder.Id));
    }

    private Task<IActionResult> RunAsync(Guid wallId, Guid boulderId, CancellationToken ct, Func<DeviceBoulderContext, Task<IActionResult>> action) =>
        DeviceBoulderCall.RunAsync(contexts, currentUser, boulders, wallId, boulderId, action, ct);
}
