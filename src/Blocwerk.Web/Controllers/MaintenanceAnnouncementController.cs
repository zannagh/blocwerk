using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Client;
using Blocwerk.Core.Services;
using Blocwerk.Web.Endpoints;
using Blocwerk.Web.Maintenance;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// Lets the autodeploy hook tell the still-live container "I am about to recreate you", so the
/// browsers and kiosk tablets connected to it can show a sentence instead of a bare reconnect
/// spinner when it disappears.
/// </summary>
/// <remarks>
/// Installation-scoped API key only, and the scheme is pinned so a browser cookie can never reach
/// it: this is a machine route, and the machine in question is the deploy hook. It writes nothing
/// but a field in memory, so there is no database work to abuse and no rate limiter beyond the key
/// itself — the message and the TTL are clamped by <see cref="IMaintenanceAnnouncer"/>, which is
/// what keeps an absurd body from turning into a permanent banner.
/// </remarks>
[ApiController]
[Route("api/v1/maintenance")]
[Authorize(Policy = BlocwerkPolicies.InstallationApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[Produces("application/json")]
public sealed class MaintenanceAnnouncementController : ControllerBase
{
    /// <summary>
    /// Caps the request body itself, well below anything the announcer would keep. Without it a
    /// megabyte of text would be read and parsed before being thrown away.
    /// </summary>
    private const int MaxBodyBytes = 4 * 1024;

    private readonly IMaintenanceAnnouncer announcer;
    private readonly UpdateSoonNotice updateSoon;
    private readonly EditActivityRegistry registry;
    private readonly DeployBusyEtaBoard etaBoard;
    private readonly EditPresenceOptions presence;
    private readonly ILogger<MaintenanceAnnouncementController> logger;

    public MaintenanceAnnouncementController(
        IMaintenanceAnnouncer announcer,
        UpdateSoonNotice updateSoon,
        EditActivityRegistry registry,
        DeployBusyEtaBoard etaBoard,
        IOptions<EditPresenceOptions> presence,
        ILogger<MaintenanceAnnouncementController> logger)
    {
        this.announcer = announcer;
        this.updateSoon = updateSoon;
        this.registry = registry;
        this.etaBoard = etaBoard;
        this.presence = presence.Value;
        this.logger = logger;
    }

    /// <summary>
    /// "An update is waiting for the busy gate": raises (or keeps alive) the "Blocwerk is updating soon" notice, but only
    /// when open editors are what holds the gate (<see cref="UpdateSoonPolicy"/>). The deploy posts this on every poll
    /// that finds the app busy; the save time is fixed by the first raise of a stretch. Answers with the beacon's state.
    /// </summary>
    /// <remarks>Antiforgery is not applicable, as for announce: the caller is a machine holding a bearer key.</remarks>
    [HttpPost("update-soon")]
    public ActionResult<AliveResponse> UpdateSoon()
    {
        var now = DateTimeOffset.UtcNow;
        var whyNot = UpdateSoonPolicy.WhyNot(registry.Snapshot(now), now, presence, etaBoard.SecondsLeft(now));
        if (whyNot is null)
        {
            var soon = updateSoon.Raise();
            logger.LogInformation(
                "Update-soon notice from API key {ApiKeyId}: noticed at {NoticedAt}, open edits save at {SaveAt}",
                User.FindFirst(ApiKeyClaimTypes.ApiKeyId)?.Value ?? "unknown",
                soon.NoticedAt,
                soon.SaveAt);
        }
        else
        {
            logger.LogInformation("Update-soon notice not raised: {Reason}", whyNot);
        }

        var saveIn = updateSoon.SaveInSeconds();
        var announcement = announcer.Current;
        return Ok(new AliveResponse(
            ProcessInstance.Id,
            ProcessInstance.StartedAt,
            announcement is not null,
            announcement?.Message,
            announcement?.ExpiresAt,
            ClientSchema.Minimum,
            saveIn is not null,
            saveIn));
    }

    /// <summary>
    /// Raises the "this server is about to be updated" notice and answers with the state as it was
    /// actually recorded — message and expiry after clamping, so the caller can log what landed
    /// rather than what it asked for.
    /// </summary>
    /// <remarks>
    /// Antiforgery is not applicable: the caller is a machine holding a bearer key, never a browser
    /// form, and no cookie can authorize this route.
    /// </remarks>
    [HttpPost("announce")]
    [RequestSizeLimit(MaxBodyBytes)]
    public ActionResult<AliveResponse> Announce([FromBody] MaintenanceAnnounceRequest? request)
    {
        var ttl = request?.EtaSeconds is { } seconds && seconds > 0
            ? TimeSpan.FromSeconds(Math.Min(seconds, (int)MaintenanceAnnouncer.MaxTtl.TotalSeconds))
            : TimeSpan.Zero;

        var announcement = announcer.Announce(request?.Message, ttl);

        logger.LogInformation(
            "Maintenance announced by API key {ApiKeyId} until {ExpiresAt} (message: {HasMessage})",
            User.FindFirst(ApiKeyClaimTypes.ApiKeyId)?.Value ?? "unknown",
            announcement.ExpiresAt,
            announcement.Message is not null);

        return Ok(new AliveResponse(
            ProcessInstance.Id,
            ProcessInstance.StartedAt,
            true,
            announcement.Message,
            announcement.ExpiresAt,
            ClientSchema.Minimum));
    }
}
