// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Blocwerk.Core.Runners;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// The bundle of a scan job (<see cref="Entities.GpuJobKind.ProcessScan"/>): a small zip of <c>job.json</c> and the wall's
/// model (<c>model.json</c>); a create job's bundle is <c>job.json</c> alone. The scan's files are not in it; the runner
/// fetches them one by one. It leaves the server, so it does not say who started the job: that stays in the copy kept with
/// the scan (<see cref="ScanJobFiles"/>). The field is sent as an empty id, because runners in use refuse a job without it.
/// </summary>
public static class ScanJobBundle
{
    /// <summary>The SHA-256 (lowercase hex) of the model as it goes into the bundle.</summary>
    public static string ModelSha256(string modelJson) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(modelJson)));

    /// <summary>Writes the bundle into the store (without <c>model.json</c> when there is no model); returns its stored name, size and SHA-256.</summary>
    public static async Task<(string Stored, long Bytes, string Sha256)> StoreAsync(
        ICaptureFileStore files, ScanJobDocument job, string? modelJson, CancellationToken ct)
    {
        var stored = await files.SaveWithAsync(
            ".zip",
            (output, _) =>
            {
                using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
                Write(zip, ScanJobDocument.FileName, (job with { RequestedBy = Guid.Empty }).ToJson());
                if (modelJson is not null)
                {
                    Write(zip, ScanJobDocument.ModelFile, modelJson);
                }

                return Task.CompletedTask;
            },
            ct);
        var path = files.ResolvePhysicalPath(stored) ?? throw new IOException("The scan job bundle was not stored.");
        return (stored, new FileInfo(path).Length, await RunnerBundle.Sha256Async(path, ct));
    }

    /// <summary>The <c>job.json</c> of a stored bundle; throws <see cref="InvalidDataException"/> when it is unreadable or gone.</summary>
    public static ScanJobDocument Read(ICaptureFileStore files, string stored)
    {
        var path = files.ResolvePhysicalPath(stored);
        if (path is null || !File.Exists(path))
        {
            throw new InvalidDataException("The scan job's bundle is gone.");
        }

        using var zip = ZipFile.OpenRead(path);
        var entry = zip.GetEntry(ScanJobDocument.FileName) ?? throw new InvalidDataException("The scan job's bundle has no job.json.");
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        return ScanJobDocument.Parse(reader.ReadToEnd());
    }

    private static void Write(ZipArchive zip, string name, string text)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
        using var stream = entry.Open();
        stream.Write(Encoding.UTF8.GetBytes(text));
    }
}
