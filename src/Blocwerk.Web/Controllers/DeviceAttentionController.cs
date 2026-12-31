// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Attention;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>"Needs your attention" for the companion app (<see cref="IAttentionService"/>). Answering has no route here.</summary>
/// <remarks>A linked device key only, never cached; both reads take the key's sync limit.</remarks>
[ApiController]
[Route("api/v1/me/attention")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceAttentionController(IAttentionService attention) : ControllerBase
{
    /// <summary>What waits for the caller's answer, grouped as the website groups it.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceAttention>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var list = await attention.ListAsync(ct);
        return Ok(new DeviceAttention(list.Count, list.Entries.Select(DeviceAttentionEntry.From).ToList(), list.MoreReports));
    }

    /// <summary>Only how many entries wait.</summary>
    [HttpGet("count")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceAttentionCount>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Count(CancellationToken ct) =>
        Ok(new DeviceAttentionCount(await attention.CountAsync(ct)));
}
