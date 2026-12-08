namespace Blocwerk.Web.Endpoints;

/// <summary>The body of <c>GET /alive</c>.</summary>
/// <param name="InstanceId">
/// Identifies the serving process. A client captures this once and reloads only when it later sees
/// a DIFFERENT value — that, and not a reachable socket, is what proves a new container is up.
/// </param>
/// <param name="StartedAt">When the serving process started.</param>
/// <param name="Maintenance">True while an announcement is live.</param>
/// <param name="Message">The announcement's text, or null for "use the client's default wording".</param>
/// <param name="MaintenanceExpiresAt">
/// When the announcement stops being shown. Null when none is live. A client that has been
/// disconnected past this point should stop claiming an update is in progress.
/// </param>
/// <param name="ClientSchemaMin">
/// The oldest offline client schema this server serves (<c>Blocwerk.Client.ClientSchema.Minimum</c>, PR 3.14). An
/// offline client below it updates through the worker and reloads once.
/// </param>
/// <param name="UpdateSoon">
/// True while an update waits for the busy gate: show "Blocwerk is updating soon, save your work".
/// </param>
/// <param name="SaveInSeconds">
/// While <paramref name="UpdateSoon"/>: seconds until open edits save by themselves (0 = now), counted from this
/// response so the client's clock does not matter. Null otherwise.
/// </param>
public sealed record AliveResponse(
    string InstanceId,
    DateTimeOffset StartedAt,
    bool Maintenance,
    string? Message,
    DateTimeOffset? MaintenanceExpiresAt,
    int ClientSchemaMin,
    bool UpdateSoon = false,
    int? SaveInSeconds = null);
