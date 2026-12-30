// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// What a boulder felt like, for the companion app: the votes on its grade, one's own vote, and the setters' decision
/// (<see cref="IGradeVoteService"/>). Every route answers <c>{ laps: [...] }</c>, one block per graded number of laps.
/// </summary>
/// <remarks>
/// A linked device key and a member of the wall; anybody else gets 404. Votes carry no names. Setting and taking back a
/// vote are absolute, so a retry is harmless.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/grade-vote")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGradeVotesController(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    IBoulderService boulders,
    IGradeVoteService votes) : ControllerBase
{
    /// <summary>The votes, and what the caller may do.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceGradeVotes>(StatusCodes.Status200OK)]
    public Task<IActionResult> Get(Guid wallId, Guid boulderId, CancellationToken ct) =>
        RunAsync(wallId, boulderId, () => Task.CompletedTask, ct);

    /// <summary>Sets the caller's vote.</summary>
    [HttpPut]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGradeVotes>(StatusCodes.Status200OK)]
    public Task<IActionResult> Put(Guid wallId, Guid boulderId, [FromBody] DeviceGradeVoteRequest request, CancellationToken ct) =>
        DeviceGradeVoteCheck.SaysNothing(request)
            ? BadRequestAsync(DeviceGradeVoteCheck.GradeMissing)
            : RunAsync(wallId, boulderId, () => DeviceGradeVoteCheck.CastAsync(votes, boulderId, request, ct), ct);

    /// <summary>Takes the caller's vote back.</summary>
    [HttpDelete]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGradeVotes>(StatusCodes.Status200OK)]
    public Task<IActionResult> Delete(Guid wallId, Guid boulderId, [FromQuery] int lap = 1, CancellationToken ct = default) =>
        RunAsync(wallId, boulderId, () => votes.WithdrawAsync(boulderId, lap, ct), ct);

    /// <summary>Keeps or moves the set grade.</summary>
    [HttpPost("decide")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGradeVotes>(StatusCodes.Status200OK)]
    public Task<IActionResult> Decide(Guid wallId, Guid boulderId, [FromBody] DeviceGradeDecisionRequest request, CancellationToken ct)
    {
        var (decision, error) = DeviceGradeVoteCheck.Read(request);
        return decision is null
            ? BadRequestAsync(error!)
            : RunAsync(wallId, boulderId, () => votes.DecideAsync(boulderId, decision, ct), ct);
    }

    private static Task<IActionResult> BadRequestAsync(string message) =>
        Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, message));

    private Task<IActionResult> RunAsync(Guid wallId, Guid boulderId, Func<Task> write, CancellationToken ct) =>
        DeviceBoulderCall.RunAsync(
            contexts,
            currentUser,
            boulders,
            wallId,
            boulderId,
            async _ =>
            {
                await write();
                return Ok(new DeviceGradeVotes(await votes.GetAsync(boulderId, ct)));
            },
            ct);
}
