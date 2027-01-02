// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldScans;

namespace Blocwerk.Core.Tests.HoldScans;

/// <summary>A store whose deletes fail, as a volume that went read-only.</summary>
public sealed class UndeletableStore(IHoldScanStore inner) : IHoldScanStore
{
    public HoldScanStoreKind Kind => inner.Kind;

    public Task PutAsync(Guid folder, HoldScanFile file, Stream content, CancellationToken ct) => inner.PutAsync(folder, file, content, ct);

    public Task<Stream?> OpenReadAsync(Guid folder, HoldScanFile file, long offset, CancellationToken ct) =>
        inner.OpenReadAsync(folder, file, offset, ct);

    public Task<long?> SizeAsync(Guid folder, HoldScanFile file, CancellationToken ct) => inner.SizeAsync(folder, file, ct);

    public Task DeleteAsync(Guid folder, CancellationToken ct) => throw new IOException("Read-only file system.");

    public Task<IReadOnlyList<Guid>> ListAsync(CancellationToken ct) => inner.ListAsync(ct);
}
