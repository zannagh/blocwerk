// <copyright file="WallRefreshApiController.Diagnostics.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Refresh.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Controllers;

/// <summary>The update diagnostics of a run, for the wall's admins, when the server records them.</summary>
public sealed partial class WallRefreshApiController
{
    /// <summary>The diagnostics file of one of the wall's runs (JSON), or 404 when there is none.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="refreshId">The run (any run of this wall, not only the current one).</param>
    /// <param name="reader">The reader.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The file, or 404.</returns>
    [HttpGet("{refreshId:guid}/diagnostics")]
    public Task<IActionResult> Diagnostics(Guid wallId, Guid refreshId, [FromServices] UpdateDiagnosticsReader reader, CancellationToken ct) =>
        ReadAsync(wallId, async () => await reader.ReadAsync(wallId, refreshId, ct) is { } bytes
            ? File(bytes, "application/json", $"update-diagnostics-{refreshId:N}.json")
            : NotFound(new ApiErrorResponse("No update diagnostics for this run: they are off on this server, or the run never matched.")));
}
