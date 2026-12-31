// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// Public gyms for the companion app (<see cref="IGymService"/>): adding and changing one, its admins and moderators, and
/// its walls. Finding one is <see cref="GymReadsController"/>.
/// </summary>
/// <remarks>
/// A linked device key only, never cached. Reads take the key's sync limit, writes its write limit. The service decides
/// every role against the database; refusals answer as <see cref="GymAnswers"/> says.
/// </remarks>
[ApiController]
[Route("api/v1/gyms")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceGymsController(IGymService gyms, IGymPreferenceService preferences) : ControllerBase
{
    /// <summary>Adds a gym, which the caller owns. Any account, up to a few gyms; app admins without a limit.</summary>
    [HttpPost]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> Create([FromBody] DeviceGymRequest? body, CancellationToken ct) =>
        WithDraft(body, async draft => StatusCode(StatusCodes.Status201Created, DeviceGym.From(await gyms.CreateAsync(draft, ct))), GymService.AppAdminsOnlyMessage);

    /// <summary>The gyms the caller helps run, by name, hidden ones too: those are in no list and no search.</summary>
    [HttpGet("mine")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceGymList>(StatusCodes.Status200OK)]
    public Task<IActionResult> Mine(CancellationToken ct) =>
        GymAnswers.RunOwnAsync(async () =>
        {
            var mine = await gyms.MineAsync(ct);
            var stars = await DeviceGymStars.OfAsync(preferences, ct);
            return Ok(new DeviceGymList(mine.Select(g => DeviceGym.From(g, stars))));
        });

    /// <summary>Changes a gym; its admins only.</summary>
    [HttpPut("{gymId:guid}")]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> Update(Guid gymId, [FromBody] DeviceGymRequest? body, CancellationToken ct) =>
        WithDraft(body, async draft => Ok(DeviceGym.From(await gyms.UpdateAsync(gymId, draft, ct))));

    /// <summary>Lets climbers add boulders to the gym's sections and mark any as gone, or no longer; the gym's own admins only.</summary>
    [HttpPut("{gymId:guid}/climbers-add-boulders")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> SetClimbersAddBoulders(Guid gymId, [FromBody] DeviceGymClimbersRequest? body, CancellationToken ct) =>
        body?.Allowed is not { } allowed
            ? Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, "allowed must be true or false."))
            : GymAnswers.RunAsync(async () =>
            {
                await gyms.SetClimbersAddBouldersAsync(gymId, allowed, ct);
                return NoContent();
            });

    /// <summary>The gym's admins and moderators; for them only.</summary>
    [HttpGet("{gymId:guid}/members")]
    [DeviceKeySyncRateLimit]
    public Task<IActionResult> Members(Guid gymId, CancellationToken ct) =>
        GymAnswers.RunAsync(async () => Ok((await gyms.MembersAsync(gymId, ct))
            .Select(m => new { userId = m.UserId, name = m.Name, role = m.Role.ToString(), isOwner = m.IsOwner })));

    /// <summary>Changes the role of one of the gym's maintainers; admins only. Somebody new accepts an invitation first.</summary>
    [HttpPut("{gymId:guid}/members/{userId:guid}")]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> SetMember(Guid gymId, Guid userId, [FromBody] DeviceGymRoleRequest? body, CancellationToken ct)
    {
        if (!Enum.TryParse<GymRole>(body?.Role, ignoreCase: true, out var role) || int.TryParse(body?.Role, out _))
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, "role must be Admin or Moderator."));
        }

        return GymAnswers.RunAsync(async () =>
        {
            await gyms.SetMemberAsync(gymId, userId, role, ct);
            return NoContent();
        });
    }

    /// <summary>Takes a person's role in the gym away; admins, or the person themselves.</summary>
    [HttpDelete("{gymId:guid}/members/{userId:guid}")]
    [DeviceKeyWriteRateLimit]
    public Task<IActionResult> RemoveMember(Guid gymId, Guid userId, CancellationToken ct) =>
        GymAnswers.RunAsync(async () =>
        {
            await gyms.RemoveMemberAsync(gymId, userId, ct);
            return NoContent();
        });

    /// <summary>The gym's walls the caller may read.</summary>
    [HttpGet("{gymId:guid}/walls")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<IReadOnlyList<DeviceGymWall>>(StatusCodes.Status200OK)]
    public Task<IActionResult> Walls(Guid gymId, CancellationToken ct) =>
        GymAnswers.RunAsync(async () => Ok((await gyms.WallsAsync(gymId, ct))
            .Select(w => new DeviceGymWall(w.Id, w.Name, w.PhotoSha256))));

    private static Task<IActionResult> WithDraft(DeviceGymRequest? body, Func<GymDraft, Task<IActionResult>> action, string refusal = GymAnswers.MaintainersOnly)
    {
        var kind = GymKind.Gym;
        if (body is null || (body.Kind is not null && (!Enum.TryParse(body.Kind, ignoreCase: true, out kind) || int.TryParse(body.Kind, out _))))
        {
            return Task.FromResult<IActionResult>(DeviceWallRefusal.Refused(StatusCodes.Status400BadRequest, "name and address are required; kind is Gym."));
        }

        return GymAnswers.RunAsync(() => action(new GymDraft(body.Name, kind, body.Address, body.Latitude, body.Longitude, body.ExternalGymId) { AddAnyway = body.AddAnyway == true }), refusal);
    }
}
