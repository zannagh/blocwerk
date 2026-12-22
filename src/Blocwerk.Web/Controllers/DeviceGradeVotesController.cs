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
    public Task<IActionResult> Get(Guid wallId, Guid boulderId, CancellationToken ct) =>
        RunAsync(wallId, boulderId, () => Task.CompletedTask, ct);

    /// <summary>Sets the caller's vote.</summary>
    [HttpPut]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> Put(Guid wallId, Guid boulderId, [FromBody] DeviceGradeVoteRequest request, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(request.Grade)
            ? BadRequestAsync("grade is required.")
            : RunAsync(wallId, boulderId, () => votes.CastAsync(boulderId, request.Lap, request.Grade, new GradeSeen(request.SetGradeSeen), ct), ct);

    /// <summary>Takes the caller's vote back.</summary>
    [HttpDelete]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> Delete(Guid wallId, Guid boulderId, [FromQuery] int lap = 1, CancellationToken ct = default) =>
        RunAsync(wallId, boulderId, () => votes.WithdrawAsync(boulderId, lap, ct), ct);

    /// <summary>Keeps or moves the set grade.</summary>
    [HttpPost("decide")]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> Decide(Guid wallId, Guid boulderId, [FromBody] DeviceGradeDecisionRequest request, CancellationToken ct)
    {
        var move = request.Action == "move";
        if ((!move && request.Action != "keep") || move == string.IsNullOrWhiteSpace(request.Grade))
        {
            return BadRequestAsync("action must be keep, or move with a grade.");
        }

        if (request.VotesSeen is not { } seen || seen.Any(v => v?.Grade is null) || seen.DistinctBy(v => v.Grade).Count() != seen.Count)
        {
            return BadRequestAsync("votesSeen must list each grade once.");
        }

        var shown = new GradeSeen(request.SetGradeSeen, seen.ToDictionary(v => v.Grade, v => v.Count));
        return RunAsync(wallId, boulderId, () => votes.DecideAsync(boulderId, new GradeDecision(request.Grade, request.Lap, shown), ct), ct);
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
