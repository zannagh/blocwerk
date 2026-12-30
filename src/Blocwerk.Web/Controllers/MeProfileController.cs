// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.AppleSignIn;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Public;
using Blocwerk.Web.Endpoints.Feed;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The caller's own profile for the companion app: the identity card and the App preferences the web profile page keeps
/// on the server (display name, home wall, grade scale, notification opt-outs), written through the same
/// <see cref="ICurrentUserService"/> calls as the page.
/// </summary>
/// <remarks>
/// The page's other App settings (appearance, zoom lens, editor toolbar) live in a browser cookie, not on the account,
/// so they are not here. Avatar changes and account security stay on the web. A linked device key only, never cached;
/// reads take the feed's rate limit, the patch the per-key write limit.
/// </remarks>
[ApiController]
[Route("api/v1/me/profile")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class MeProfileController : ControllerBase
{
    private readonly ICurrentUserService currentUser;
    private readonly IAppleSignInService apple;

    public MeProfileController(ICurrentUserService currentUser, IAppleSignInService apple)
    {
        this.currentUser = currentUser;
        this.apple = apple;
    }

    /// <summary>The caller's identity and preferences.</summary>
    [HttpGet]
    [EnableRateLimiting(FeedEndpoints.RateLimitPolicy)]
    [ProducesResponseType<MeProfileResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get()
    {
        try
        {
            return Ok(await ProfileAsync());
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
    }

    /// <summary>Changes the fields sent (a merge patch, <see cref="ProfilePatch"/>) and answers the whole profile.</summary>
    [HttpPatch]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<MeProfileResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Patch([FromBody] JsonElement body)
    {
        var (patch, error) = ProfilePatch.Parse(body);
        if (patch is null)
        {
            return BadRequest(new ApiErrorResponse(error!));
        }

        try
        {
            // Before any write, so a refusal changes nothing; the name already stored is not checked again.
            if (patch.SetsDisplayName
                && !ProhibitedWordList.AllowsChange(patch.DisplayName, (await currentUser.GetCurrentUserAsync()).CustomDisplayName))
            {
                return BadRequest(new ApiErrorResponse(ProhibitedWordList.Message));
            }

            if (await RefusesMadeUpAsync(patch))
            {
                return BadRequest(new ApiErrorResponse(new MadeUpNameRefusedException().Message));
            }

            if (await HomeRefusedAsync(patch) is { } refused)
            {
                return refused;
            }

            await ApplyAsync(patch);
            currentUser.InvalidateCache();
            return Ok(await ProfileAsync());
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
    }

    /// <summary>A made-up name where the real one was shown before.</summary>
    private async Task<bool> RefusesMadeUpAsync(ProfilePatch patch)
    {
        if (patch.ShownOnPublicWalls != ShownAs.MadeUp && patch.ShownInGyms != ShownAs.MadeUp)
        {
            return false;
        }

        var user = await currentUser.GetCurrentUserAsync();
        return (patch.ShownOnPublicWalls == ShownAs.MadeUp && !OwnSharingAnswer.AllowsMadeUpOnPublicWalls(user))
            || (patch.ShownInGyms == ShownAs.MadeUp && !OwnSharingAnswer.AllowsMadeUpInGyms(user));
    }

    /// <summary>
    /// Sets the home first, the one write that can be refused, so a refusal changes nothing. At most one of the two has a
    /// value (<see cref="ProfilePatch.Parse"/>), and it is written before the other's null, which cannot be refused.
    /// </summary>
    private async Task<IActionResult?> HomeRefusedAsync(ProfilePatch patch)
    {
        try
        {
            if (patch.HomeGymId is not null)
            {
                await currentUser.SetHomeGymAsync(patch.HomeGymId);
            }

            if (patch.SetsHomeWall)
            {
                await currentUser.SetHomeWallAsync(patch.HomeWallId);
            }

            if (patch.SetsHomeGym && patch.HomeGymId is null)
            {
                await currentUser.SetHomeGymAsync(null);
            }

            return null;
        }
        catch (NotAWallMemberException)
        {
            return BadRequest(new ApiErrorResponse("homeWallId must be a wall you are a member of, or a public one."));
        }
        catch (GymNotVisibleException)
        {
            return BadRequest(new ApiErrorResponse("homeGymId must be a gym you can see."));
        }
    }

    private async Task ApplyAsync(ProfilePatch patch)
    {
        if (patch.SetsDisplayName)
        {
            await currentUser.SetDisplayNameAsync(patch.DisplayName);
        }

        if (patch.PreferFontGrades is { } preferFont)
        {
            await currentUser.SetPreferFontGradesAsync(preferFont);
        }

        if (patch.PrefersUsualScaleInGyms is { } usualScale)
        {
            await currentUser.SetPrefersUsualScaleInGymsAsync(usualScale);
        }

        if (patch.SharesInfoOnPublicWalls is { } shares)
        {
            await currentUser.SetSharesInfoOnPublicWallsAsync(shares);
        }

        if (patch.SharesInfoInGyms is { } sharesInGyms)
        {
            await currentUser.SetSharesInfoInGymsAsync(sharesInGyms);
        }

        if (patch.ShownOnPublicWalls is { } onPublicWalls)
        {
            await currentUser.SetShownOnPublicWallsAsync(onPublicWalls);
        }

        if (patch.ShownInGyms is { } inGyms)
        {
            await currentUser.SetShownInGymsAsync(inGyms);
        }

        if (patch.TimeZone is { } zone)
        {
            await currentUser.SetTimeZoneAsync(zone);
        }

        foreach (var (type, enabled) in patch.Notifications)
        {
            await currentUser.SetNotificationDisabledAsync(type, disabled: !enabled);
        }
    }

    private async Task<MeProfileResponse> ProfileAsync()
    {
        var user = await currentUser.GetCurrentUserAsync();
        return MeProfileResponse.From(user, await apple.IsLinkedAsync(user.Id));
    }
}
