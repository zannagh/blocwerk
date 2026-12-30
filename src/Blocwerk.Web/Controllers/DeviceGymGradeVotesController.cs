// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Access;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The grade votes of a boulder in a gym's section for the companion app, with the bodies and answers of a wall's
/// (<see cref="DeviceGradeVotesController"/>).
/// </summary>
/// <remarks>A linked device key only, never cached. <see cref="IGradeVoteService"/> decides who votes and who decides.</remarks>
[ApiController]
[Route("api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/grade-vote")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymGradeVotesController(ISectionBoulderService boulders, IGradeVoteService votes) : ControllerBase
{
    /// <summary>The votes, and what the caller may do.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceGradeVotes>(StatusCodes.Status200OK)]
    public Task<IActionResult> Get(Guid gymId, Guid boulderId, CancellationToken ct = default) =>
        RunAsync(gymId, boulderId, () => Task.CompletedTask, ct);

    /// <summary>Sets the caller's vote.</summary>
    [HttpPut]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGradeVotes>(StatusCodes.Status200OK)]
    public Task<IActionResult> Put(Guid gymId, Guid boulderId, [FromBody] DeviceGradeVoteRequest request, CancellationToken ct = default) =>
        DeviceGradeVoteCheck.SaysNothing(request)
            ? BadRequestAsync(DeviceGradeVoteCheck.GradeMissing)
            : RunAsync(gymId, boulderId, () => DeviceGradeVoteCheck.CastAsync(votes, boulderId, request, ct), ct);

    /// <summary>
    /// Takes the caller's vote back. That works also where the caller no longer reads the boulder, and is then answered
    /// with no laps, alike whether there was a vote, a boulder or nothing.
    /// </summary>
    [HttpDelete]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGradeVotes>(StatusCodes.Status200OK)]
    public Task<IActionResult> Delete(Guid gymId, Guid boulderId, [FromQuery] int lap = 1, CancellationToken ct = default) =>
        DeviceGymBoulderCall.TakeBackAsync(
            boulders,
            gymId,
            boulderId,
            () => RunAsync(gymId, boulderId, () => votes.WithdrawAsync(boulderId, lap, ct), ct),
            async () =>
            {
                await votes.WithdrawAsync(boulderId, lap, ct);
                return Ok(new DeviceGradeVotes([]));
            },
            ct);

    /// <summary>Keeps or moves the set grade.</summary>
    [HttpPost("decide")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceGradeVotes>(StatusCodes.Status200OK)]
    public Task<IActionResult> Decide(Guid gymId, Guid boulderId, [FromBody] DeviceGradeDecisionRequest request, CancellationToken ct = default)
    {
        var (decision, error) = DeviceGradeVoteCheck.Read(request);
        return decision is null
            ? BadRequestAsync(error!)
            : RunAsync(gymId, boulderId, () => votes.DecideAsync(boulderId, decision, ct), ct);
    }

    private static Task<IActionResult> BadRequestAsync(string message) =>
        Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, message));

    private Task<IActionResult> RunAsync(Guid gymId, Guid boulderId, Func<Task> write, CancellationToken ct) =>
        DeviceGymBoulderCall.RunAsync(
            boulders,
            gymId,
            boulderId,
            async _ =>
            {
                try
                {
                    await write();
                }
                catch (Exception ex) when (ex is not TermsNotAcceptedException && DeviceBoulderActionRefusal.From(ex) is { } refusal)
                {
                    return refusal;
                }

                return Ok(new DeviceGradeVotes(await votes.GetAsync(boulderId, ct)));
            },
            ct);
}
