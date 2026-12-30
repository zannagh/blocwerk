// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The caller's hangboard and pull-up sessions while they are under way, by the key the client made for each: saved after
/// every set, so none is lost, and thrown away again.
/// </summary>
/// <remarks>Antiforgery does not apply, for the reason given at <see cref="MeTrainingController"/>.</remarks>
[ApiController]
[Route("api/v1/me/training")]
[Authorize(Policy = BlocwerkPolicies.UserApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[Produces("application/json")]
[IgnoreAntiforgeryToken]
[Tags("MeTraining")]
public sealed class MeTrainingByKeyController(ITrainingService training) : ControllerBase
{
    private const double SecondsOfADay = 86400;
    private const string EmptyKey = "The key must not be the empty id.";

    /// <summary>
    /// Saves a hangboard session with all its sets so far. The same state again, or an earlier one that arrives late,
    /// changes nothing and answers the session as saved; 410 once it was thrown away.
    /// </summary>
    [HttpPut("hangboard/by-key/{key:guid}")]
    [ProducesResponseType<HangboardSessionResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SaveHangboard(Guid key, [FromBody] HangboardTotalsRequest request)
    {
        var wrong = TrainingRefusals.Hangboard(request.EdgeSizeMm, request.DurationSeconds, request.Sets)
            ?? (request.DurationSeconds > SecondsOfADay ? "The hanging time must be at most 24 hours." : null);
        if (wrong is not null)
        {
            return Refused(wrong);
        }

        if (Refusal(key, request, out var first, out var last) is { } refusal)
        {
            return Refused(refusal);
        }

        var session = await training.SaveHangboardTotalsAsync(new HangboardTotals
        {
            Key = key,
            Revision = request.Revision,
            Sets = request.Sets,
            EdgeSizeMm = request.EdgeSizeMm,
            AdditionalWeightKg = request.AdditionalWeightKg,
            Duration = TimeSpan.FromSeconds(request.DurationSeconds),
            StartedAt = first,
            LastSetAt = last,
        });
        return session is null ? ThrownAway() : Ok(session.ToResponse());
    }

    /// <summary>Saves a pull-up session with all its sets so far, by the rules of the hangboard route.</summary>
    [HttpPut("pullups/by-key/{key:guid}")]
    [ProducesResponseType<PullupSessionResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SavePullups(Guid key, [FromBody] PullupTotalsRequest request)
    {
        if (TrainingRefusals.Pullups(request.Repetitions, request.Sets) is { } wrong)
        {
            return Refused(wrong);
        }

        if (Refusal(key, request, out var first, out var last) is { } refusal)
        {
            return Refused(refusal);
        }

        var session = await training.SavePullupTotalsAsync(new PullupTotals
        {
            Key = key,
            Revision = request.Revision,
            Sets = request.Sets,
            Repetitions = request.Repetitions,
            AdditionalWeightKg = request.AdditionalWeightKg,
            StartedAt = first,
            LastSetAt = last,
        });
        return session is null ? ThrownAway() : Ok(session.ToResponse());
    }

    /// <summary>Throws a hangboard session away, whether any of it was saved or not.</summary>
    [HttpDelete("hangboard/by-key/{key:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DiscardHangboard(Guid key)
    {
        if (key == Guid.Empty)
        {
            return Refused(EmptyKey);
        }

        await training.ThrowAwayHangboardAsync(key);
        return NoContent();
    }

    /// <summary>Throws a pull-up session away, whether any of it was saved or not.</summary>
    [HttpDelete("pullups/by-key/{key:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DiscardPullups(Guid key)
    {
        if (key == Guid.Empty)
        {
            return Refused(EmptyKey);
        }

        await training.ThrowAwayPullupsAsync(key);
        return NoContent();
    }

    private static string? Refusal(Guid key, TrainingTotalsRequest request, out DateTimeOffset first, out DateTimeOffset last) =>
        request.Read(out first, out last) ?? (key == Guid.Empty ? EmptyKey : null);

    private ObjectResult ThrownAway() =>
        StatusCode(StatusCodes.Status410Gone, new ApiErrorResponse("This session was thrown away."));

    private BadRequestObjectResult Refused(string message) => BadRequest(new ApiErrorResponse(message));
}
