// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.ScanView.Transfer;

/// <summary>
/// Carries a wall's scan view (zoom tiles, cameras, mesh) from the instance a scan update ran on to one that received the
/// update through the journal replay, which does not carry them. For installation administrators only.
/// </summary>
public interface IScanViewTransferService
{
    /// <summary>The acting user's id when they administer this installation, else <see cref="UnauthorizedAccessException"/>.</summary>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The user's id.</returns>
    Task<Guid> EnsureAdminAsync(CancellationToken ct);

    /// <summary>Writes the wall's scan view package (a zip) to <paramref name="target"/>.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="target">A writable stream.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The manifest written.</returns>
    Task<ScanViewPackage> ExportAsync(Guid wallId, Stream target, CancellationToken ct);

    /// <summary>Imports a package (a seekable zip); with <paramref name="dryRun"/> only checks.</summary>
    /// <param name="zip">The package.</param>
    /// <param name="dryRun">Only check.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The report.</returns>
    Task<ScanViewImportReport> ImportAsync(Stream zip, bool dryRun, CancellationToken ct);
}
