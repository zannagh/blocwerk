// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Counts how often a stored file is opened, by bytes or by path.</summary>
public sealed class CountingFileStore(ICaptureFileStore inner) : ICaptureFileStore
{
    public int Opened { get; private set; }

    public Task<string> SaveAsync(byte[] bytes, string extension, CancellationToken ct) => inner.SaveAsync(bytes, extension, ct);

    public Task<string> SaveStreamAsync(Stream content, string extension, long maxBytes, CancellationToken ct) =>
        inner.SaveStreamAsync(content, extension, maxBytes, ct);

    public Task<byte[]?> ReadAsync(string storedName, CancellationToken ct)
    {
        Opened++;
        return inner.ReadAsync(storedName, ct);
    }

    public string? ResolvePhysicalPath(string storedName)
    {
        Opened++;
        return inner.ResolvePhysicalPath(storedName);
    }

    public void Delete(string? storedName) => inner.Delete(storedName);
}
