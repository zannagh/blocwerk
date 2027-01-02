// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldScans;

namespace Blocwerk.Core.Tests.HoldScans;

/// <summary>A store that runs <paramref name="beforeDelete"/> before it removes a scan.</summary>
public sealed class HookedStore(IHoldScanStore inner, Func<Guid, Task> beforeDelete) : IHoldScanStore
{
    public HoldScanStoreKind Kind => inner.Kind;

    public Task PutAsync(Guid folder, HoldScanFile file, Stream content, CancellationToken ct) => inner.PutAsync(folder, file, content, ct);

    public Task<Stream?> OpenReadAsync(Guid folder, HoldScanFile file, long offset, CancellationToken ct) =>
        inner.OpenReadAsync(folder, file, offset, ct);

    public Task<long?> SizeAsync(Guid folder, HoldScanFile file, CancellationToken ct) => inner.SizeAsync(folder, file, ct);

    public async Task DeleteAsync(Guid folder, CancellationToken ct)
    {
        await beforeDelete(folder);
        await inner.DeleteAsync(folder, ct);
    }

    public Task<IReadOnlyList<Guid>> ListAsync(CancellationToken ct) => inner.ListAsync(ct);
}
