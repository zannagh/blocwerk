// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;

namespace Blocwerk.Core.Tests.ScanImport.Viewer;

/// <summary>A capture store that runs <paramref name="hook"/> once, just before its <paramref name="at"/>-th write (from 1).</summary>
/// <param name="inner">The real store.</param>
/// <param name="at">Which write.</param>
/// <param name="hook">What happens then, e.g. the update being applied elsewhere.</param>
internal sealed class HookedCaptureFileStore(ICaptureFileStore inner, int at, Func<Task> hook) : ICaptureFileStore
{
    private int writes;

    public async Task<string> SaveAsync(byte[] bytes, string extension, CancellationToken ct)
    {
        if (++writes == at)
        {
            await hook();
        }

        return await inner.SaveAsync(bytes, extension, ct);
    }

    public Task<string> SaveStreamAsync(Stream content, string extension, long maxBytes, CancellationToken ct) =>
        inner.SaveStreamAsync(content, extension, maxBytes, ct);

    public Task<byte[]?> ReadAsync(string storedName, CancellationToken ct) => inner.ReadAsync(storedName, ct);

    public string? ResolvePhysicalPath(string storedName) => inner.ResolvePhysicalPath(storedName);

    public void Delete(string? storedName) => inner.Delete(storedName);
}
