// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Recognition.Live;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>
/// Wall Training for the companion app, as the web's pages: the owner's projects and quota, the photo upload, a project's
/// name and source statement, deleting it, its versions, "Edit again" and "Withdraw", through the same services
/// (<see cref="ITrainingAccessService"/>, <see cref="ITrainingProjectService"/>, <see cref="ITrainingBundleService"/>) and
/// so under the same rules: the owner only, new work only while switched on, looking, withdrawing and deleting always.
/// </summary>
/// <remarks>
/// A linked device key only, never cached; a plain personal key, a wall key and a cookie get 404 as on every device route
/// (the browser keeps its own routes). Another user's project, or one that is gone, is a bare 404. A refusal is 400
/// <c>{ message }</c> for the photo or the statement, 403 <c>{ message }</c> while switched off, 409 <c>{ message }</c> for
/// a project that can no longer be changed.
/// </remarks>
[ApiController]
[Route("api/v1/me/wall-training")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed partial class MeWallTrainingController(
    ITrainingAccessService access,
    ITrainingProjectService projects,
    ITrainingBundleService bundles,
    ILogger<MeWallTrainingController> logger,
    RecognitionPreviews? previews = null) : ControllerBase
{
    /// <summary>The answer for a project that can no longer be changed (confirmed, withdrawn), as on the web.</summary>
    public const string NoLongerChangeable = "This project can no longer be changed.";

    /// <summary>Whether the caller sees Wall Training, may add work, their quota and their projects.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceTrainingOverview>(StatusCodes.Status200OK)]
    public Task<IActionResult> Overview(CancellationToken ct) => RunAsync(async () =>
    {
        var entry = await access.MineAsync(ct);
        if (!entry.Visible)
        {
            return Ok(new DeviceTrainingOverview(false, false, null, []));
        }

        var usage = DeviceTrainingUsage.From(await projects.UsageAsync(ct));
        var list = (await projects.ListAsync(ct)).Select(DeviceTrainingItem.From).ToList();
        return Ok(new DeviceTrainingOverview(true, entry.Enabled, usage, list, entry.NoticeUnread ? DeviceTrainingNotice.Current : null));
    });

    /// <summary>
    /// The caller read the overview's <c>notice</c> in this version. Uploads and edits are 403 before that. 400 for another
    /// version than the current one: read the overview again and show the new text.
    /// </summary>
    [HttpPost("notice")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    public Task<IActionResult> ReadNotice([FromBody] DeviceTrainingNoticeRead? body, CancellationToken ct) => RunAsync(async () =>
    {
        await access.ReadNoticeAsync(body?.Version ?? 0, ct);
        return NoContent();
    });

    /// <summary>
    /// Uploads a photo as a new project: <c>multipart/form-data</c> with the file in <c>photo</c>, as the web's form. JPEG,
    /// PNG, WebP or HEIC within the size, pixel and quota limits; detection starts in the background.
    /// </summary>
    [HttpPost("projects")]
    [DisableFormValueModelBinding]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceTrainingCreated>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    public Task<IActionResult> Upload([FromServices] BlocwerkSettings settings, CancellationToken ct) => RunAsync(async () =>
    {
        // Decide first, read second, as the web's upload does.
        await projects.EnsureCanUploadAsync(0, ct);
        var id = await WallTrainingUploadBody.ReadAsync(HttpContext, settings.Training.MaxUploadBytes, photo => projects.CreateAsync(photo, ct), ct);
        return Ok(new DeviceTrainingCreated(id));
    });

    /// <summary>The project page's facts, the stored source statement and what it still lacks.</summary>
    [HttpGet("projects/{projectId:guid}")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceTrainingProject>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Project(Guid projectId, CancellationToken ct) => RunAsync(() => DetailAsync(projectId, ct));

    /// <summary>Renames a draft project (at most 200 characters); answers the project.</summary>
    [HttpPatch("projects/{projectId:guid}")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceTrainingProject>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Rename(Guid projectId, [FromBody] DeviceTrainingTitle? body, CancellationToken ct) =>
        body?.Title is not { } title
            ? Task.FromResult<IActionResult>(BadRequest(new ApiErrorResponse("Send { title }.")))
            : ChangeAsync(projectId, () => projects.RenameAsync(projectId, title, ct), ct);

    /// <summary>Stores where the photo comes from (the web's "Where is the photo from?"); answers the project.</summary>
    [HttpPut("projects/{projectId:guid}/rights")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceTrainingProject>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> SaveRights(Guid projectId, [FromBody] DeviceTrainingRights? body, CancellationToken ct) =>
        body is null
            ? Task.FromResult<IActionResult>(BadRequest(new ApiErrorResponse("Send { source, detail, licenceName, licenceText, authorCredit, accepted }.")))
            : ChangeAsync(projectId, () => projects.SaveRightsAsync(projectId, body.ToRights(), ct), ct);

    /// <summary>Removes the photo and everything labelled on it at once. Also while switched off.</summary>
    [HttpDelete("projects/{projectId:guid}")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Delete(Guid projectId, CancellationToken ct) => RunAsync(async () =>
        await projects.DeleteAsync(projectId, ct) ? NoContent() : NotFound());

    /// <summary>The project's preview picture (people already grey), what the web's list and editors show.</summary>
    [HttpGet("projects/{projectId:guid}/preview")]
    [DeviceKeySyncRateLimit]
    [Produces("image/jpeg")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Preview(Guid projectId, CancellationToken ct) => RunAsync(async () =>
        await projects.PreviewPathAsync(projectId, ct) is { } path ? PhysicalFile(path, "image/jpeg") : NotFound());

    /// <summary>
    /// What the detection has found on the photo so far, to draw while it runs. 204 when none is running: read the draft's
    /// <c>detection</c>. Ask about once a second, with the attempt and version of the last answer.
    /// </summary>
    [HttpGet("projects/{projectId:guid}/recognition")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceRecognitionPreview>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Recognition(
        Guid projectId, [FromQuery] Guid? attempt = null, [FromQuery] int since = 0, CancellationToken ct = default) => RunAsync(async () =>
        await projects.IsMineAsync(projectId, ct) ? DeviceRecognitionPreview.Answer(previews, projectId, attempt, since, editor: true) : NotFound());

    /// <summary>The confirmed versions and what the administrator decided on each.</summary>
    [HttpGet("projects/{projectId:guid}/versions")]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<IReadOnlyList<DeviceTrainingVersion>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Versions(Guid projectId, CancellationToken ct) => RunAsync(async () =>
        await projects.GetAsync(projectId, ct) is null
            ? NotFound()
            : Ok((await bundles.VersionsAsync(projectId, ct)).Select(DeviceTrainingVersion.From).ToList()));

    /// <summary>"Edit again": a new draft on a confirmed project; the confirmed versions stay. Answers the project.</summary>
    [HttpPost("projects/{projectId:guid}/edit-again")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceTrainingProject>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> EditAgain(Guid projectId, CancellationToken ct) =>
        ChangeAsync(projectId, () => bundles.EditAgainAsync(projectId, ct), ct);

    /// <summary>"Withdraw": every version leaves later exports and the files go at once. Also while switched off.</summary>
    [HttpPost("projects/{projectId:guid}/withdraw")]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceTrainingProject>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Withdraw(Guid projectId, CancellationToken ct) =>
        ChangeAsync(projectId, () => bundles.WithdrawAsync(projectId, ct), ct);
}
