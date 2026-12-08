// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The Activity page's year selector: the years the caller has anything logged in, and one year's grid, from the page's
/// own calls (<see cref="IProgressionService.GetActivityYearsAsync"/>, <see cref="IProgressionService.GetActivityGridForYearAsync"/>).
/// So a history older than <c>activity-grid</c>'s 260 weeks can be shown.
/// </summary>
/// <remarks>The same key as the other <c>/api/v1/me</c> progression reads: any personal key, the caller's own data only.</remarks>
[ApiController]
[Route("api/v1/me")]
[Authorize(Policy = BlocwerkPolicies.UserApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[Produces("application/json")]
public sealed class MeActivityYearsController(IProgressionService progression) : ControllerBase
{
    /// <summary>The earliest year a grid is answered for.</summary>
    public const int MinYear = 1900;

    /// <summary>The years with any of the caller's activity, oldest first; the current year when there is none.</summary>
    [HttpGet("activity-years")]
    [ProducesResponseType<IReadOnlyList<int>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<int>>> Years() =>
        Ok(await progression.GetActivityYearsAsync());

    /// <summary>
    /// One calendar year's per-day intensity, padded to whole Sunday-started weeks like the web's grid (so the first and
    /// last columns may hold days of the neighbouring years).
    /// </summary>
    [HttpGet("activity-grid/{year:int}")]
    [ProducesResponseType<IReadOnlyList<DayActivityResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<DayActivityResponse>>> YearGrid(int year)
    {
        if (year < MinYear || year > DateTimeOffset.UtcNow.Year + 1)
        {
            return BadRequest(new ApiErrorResponse($"year must be between {MinYear} and next year."));
        }

        var grid = await progression.GetActivityGridForYearAsync(year);
        return Ok(grid.Select(d => d.ToResponse()).ToList());
    }
}
