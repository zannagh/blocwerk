// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.ScanView.Transfer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// A wall's scan view (zoom tiles, cameras, mesh) as a package, for the rollout script: the journal replay carries the
/// update's panels and holds but not the scan view. Export on the instance the scan update ran on, import (a dry run unless
/// <c>dryRun=false</c>) after the journal replay. Authorised like the journal routes: API key scheme, a personal key with
/// write access, and the service requires the key's owner to administer the installation.
/// </summary>
[ApiController]
[Route("api/v1/admin/scan-view")]
[Authorize(Policy = BlocwerkPolicies.HumanOrUserApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[Produces("application/json")]
[IgnoreAntiforgeryToken]
public sealed class ScanViewAdminController(IScanViewTransferService transfer) : ControllerBase
{
    /// <summary>The largest package taken (tiles and mesh of a wall; scan 3 of The Attic is about 40 MB).</summary>
    public const long MaxPackageBytes = 1024L * 1024 * 1024;

    /// <summary>The wall's scan view package (zip); 404 when the wall shows no scan view.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The zip.</returns>
    [HttpGet("export")]
    public Task<IActionResult> Export([FromQuery] Guid wallId, CancellationToken ct = default) =>
        RunAsync(async () =>
        {
            var file = TempFile();
            try
            {
                await transfer.ExportAsync(wallId, file, ct);
            }
            catch
            {
                await file.DisposeAsync();
                throw;
            }

            file.Position = 0;
            return File(file, "application/zip", $"scan-view-{wallId:N}-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}.zip");
        });

    /// <summary>
    /// Imports a package (the zip as the body). 200 with the report for a dry run or a done import; 409 with the report when
    /// a real import was refused (an item that does not fit, or a write that failed and was taken back).
    /// </summary>
    /// <param name="dryRun">Only check (the default).</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The report.</returns>
    [HttpPost("import")]
    [RequestSizeLimit(MaxPackageBytes)]
    public Task<IActionResult> Import([FromQuery] bool dryRun = true, CancellationToken ct = default) =>
        RunAsync(async () =>
        {
            // Refuse a non-admin before spooling the body; a zip must be read from a seekable copy.
            await transfer.EnsureAdminAsync(ct);
            await using var file = TempFile();
            await Request.Body.CopyToAsync(file, ct);
            file.Position = 0;
            var report = await transfer.ImportAsync(file, dryRun, ct);

            // A dry run always answers 200 with what it found; a real run 409 when it wrote nothing for a reason.
            var refused = report.FatalErrors.Count > 0 || report.Items.Any(i => i.Outcome == ScanViewImportOutcome.Refused);
            return report.DryRun || report.Applied || !refused ? Ok(report) : Conflict(report);
        });

    private static FileStream TempFile() => new(
        Path.GetTempFileName(), FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose | FileOptions.Asynchronous);

    private async Task<IActionResult> RunAsync(Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (UnauthorizedAccessException)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse("Only an administrator of this installation may export or import a scan view."));
        }
        catch (UserFacingException ex)
        {
            return NotFound(new ApiErrorResponse(ex.Message));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new ApiErrorResponse(ex.Message));
        }
        catch (InvalidDataException ex)
        {
            return BadRequest(new ApiErrorResponse($"The package is not a readable zip: {ex.Message}"));
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge, new ApiErrorResponse($"The package is larger than {MaxPackageBytes / (1024 * 1024)} MB."));
        }
    }
}
