// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.HoldScans;

/// <summary>
/// Where hold scans' files are kept. A scan is a folder named by a <see cref="Guid"/> the server made, and its files are
/// those of <see cref="HoldScanFile"/>, so nothing from outside ever becomes a path or a key.
/// </summary>
public interface IHoldScanStore
{
    HoldScanStoreKind Kind { get; }

    /// <summary>Stores a file whole: on any failure what was there before stays, and no part of the new one.</summary>
    Task PutAsync(Guid folder, HoldScanFile file, Stream content, CancellationToken ct);

    /// <summary>The file from <paramref name="offset"/> on, or null when it is not there.</summary>
    Task<Stream?> OpenReadAsync(Guid folder, HoldScanFile file, long offset, CancellationToken ct);

    /// <summary>The file's size, or null when it is not there.</summary>
    Task<long?> SizeAsync(Guid folder, HoldScanFile file, CancellationToken ct);

    /// <summary>Removes the scan, its record first so that a part-removed scan is never taken for one to restore.</summary>
    Task DeleteAsync(Guid folder, CancellationToken ct);

    /// <summary>Every scan's folder.</summary>
    Task<IReadOnlyList<Guid>> ListAsync(CancellationToken ct);
}
