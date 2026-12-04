// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;

namespace Blocwerk.Core.Tests.ScanImport.Viewer;

/// <summary>A capture store whose <paramref name="failAt"/>-th write (from 1) fails, as a full disk would.</summary>
/// <param name="inner">The real store.</param>
/// <param name="failAt">Which write fails.</param>
internal sealed class FailingCaptureFileStore(ICaptureFileStore inner, int failAt) : ICaptureFileStore
{
    private int writes;

    public Task<string> SaveAsync(byte[] bytes, string extension, CancellationToken ct) =>
        ++writes == failAt ? throw new IOException("No space left on device.") : inner.SaveAsync(bytes, extension, ct);

    public Task<string> SaveStreamAsync(Stream content, string extension, long maxBytes, CancellationToken ct) =>
        inner.SaveStreamAsync(content, extension, maxBytes, ct);

    public Task<byte[]?> ReadAsync(string storedName, CancellationToken ct) => inner.ReadAsync(storedName, ct);

    public string? ResolvePhysicalPath(string storedName) => inner.ResolvePhysicalPath(storedName);

    public void Delete(string? storedName) => inner.Delete(storedName);
}
