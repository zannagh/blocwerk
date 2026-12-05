// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Diagnostics;
using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Capture.Scan;
using Xunit.Abstractions;

namespace Blocwerk.Core.Tests.Scan.Bench;

/// <summary>
/// Where the server's time per small scan file goes: the whole route, the service alone, the disk work alone, and the
/// database commands each PUT runs. Off unless <c>SCAN_BENCH</c> is set (a measurement, not a check); with
/// <c>BLOCWERK_TEST_PG</c> it runs on PostgreSQL too. Prints to the test output and to <c>SCAN_BENCH_OUT</c> if set.
/// </summary>
public class ScanSmallFileBench(ITestOutputHelper output)
{
    private const int Parallel = 16;

    private static readonly bool On = Environment.GetEnvironmentVariable("SCAN_BENCH") is { Length: > 0 };

    private static int Count => int.TryParse(Environment.GetEnvironmentVariable("SCAN_BENCH_FILES"), out var n) ? n : 2000;

    [Fact]
    public async Task SmallFiles_OnSqlite()
    {
        if (!On)
        {
            return;
        }

        using var h = new WallTestHarness();
        await RunAsync(h, "sqlite");
    }

    [Fact]
    public async Task SmallFiles_OnPostgres()
    {
        if (!On || !PostgresTestDatabase.Enabled)
        {
            return;
        }

        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        await RunAsync(h, "postgres");
    }

    private async Task RunAsync(WallTestHarness h, string db)
    {
        using var s = new ScanScenario(h, options: new ScanUploadOptions { MaxWaitingScansPerWall = 100 });
        await s.SeedScanWallAsync();
        var lines = new List<string> { $"== {db}: {Count} files of 100 kB, {Parallel} at a time ==" };

        var direct = await TimeAsync(s, h, Parallel, (scanId, name, bytes) => s.PutAsync(scanId, name, bytes));
        lines.Add(Line("service, 16 at a time", direct));
        var sequential = await TimeAsync(s, h, 1, (scanId, name, bytes) => s.PutAsync(scanId, name, bytes), count: Math.Min(Count, 500));
        lines.Add(Line("service, one at a time", sequential));

        await using var app = await BenchHost.StartAsync(s);
        using var client = BenchHost.Client(app);
        var http = await TimeAsync(s, h, Parallel, async (scanId, name, bytes) =>
        {
            var response = await client.PutAsync($"/api/walls/{h.WallId}/scans/{scanId}/files/{name}", new ByteArrayContent(bytes));
            response.EnsureSuccessStatusCode();
        });
        lines.Add(Line("HTTP route, 16 at a time", http));
        lines.Add(Line("HTTP route, packs of 64 MB, 2 at a time", await PacksAsync(s, h, client)));

        lines.Add(Line("disk only (write, hash, move), 16 at a time", await DiskOnlyAsync()));
        lines.Add(await CommandsPerPutAsync(s, h));
        foreach (var line in lines)
        {
            output.WriteLine(line);
        }

        if (Environment.GetEnvironmentVariable("SCAN_BENCH_OUT") is { Length: > 0 } file)
        {
            await File.AppendAllLinesAsync(file, lines);
        }
    }

    private static string Line(string what, (TimeSpan Elapsed, int Files) run) =>
        $"{what,-46} {run.Files,6} files {run.Elapsed.TotalSeconds,7:F2} s  {run.Files / run.Elapsed.TotalSeconds,8:F0} files/s  {run.Elapsed.TotalMilliseconds / run.Files,7:F2} ms/file";

    /// <summary>Begins a new scan of small files and sends them all with <paramref name="put"/>, <paramref name="parallel"/> at a time.</summary>
    private static async Task<(TimeSpan Elapsed, int Files)> TimeAsync(
        ScanScenario s, WallTestHarness h, int parallel, Func<Guid, string, byte[], Task> put, int? count = null)
    {
        var (manifest, files) = BenchPackage.Build(h.WallId, count ?? Count);
        var begun = await s.Service.BeginAsync(h.WallId, manifest, CancellationToken.None);
        var names = begun.Missing.Where(n => n.StartsWith("depth/", StringComparison.Ordinal) || n.StartsWith("confidence/", StringComparison.Ordinal)).ToList();
        var watch = Stopwatch.StartNew();
        await System.Threading.Tasks.Parallel.ForEachAsync(
            names, new ParallelOptions { MaxDegreeOfParallelism = parallel }, async (name, _) => await put(begun.ScanId, name, files[name]));
        watch.Stop();
        await FinishAsync(s, h, begun.ScanId, files);
        return (watch.Elapsed, names.Count);
    }

    /// <summary>The same small files in packs of at most 64 MB through the pack route, two packs at a time.</summary>
    private static async Task<(TimeSpan Elapsed, int Files)> PacksAsync(ScanScenario s, WallTestHarness h, HttpClient client)
    {
        var (manifest, files) = BenchPackage.Build(h.WallId, Count);
        var begun = await s.Service.BeginAsync(h.WallId, manifest, CancellationToken.None);
        var names = begun.Missing.Where(n => n.StartsWith("depth/", StringComparison.Ordinal) || n.StartsWith("confidence/", StringComparison.Ordinal)).ToList();
        var packs = new List<List<string>> { new() };
        long size = 0;
        foreach (var name in names)
        {
            if (size + files[name].Length > ScanPackageLimits.MaxPackBytes)
            {
                packs.Add([]);
                size = 0;
            }

            packs[^1].Add(name);
            size += files[name].Length;
        }

        var watch = Stopwatch.StartNew();
        await System.Threading.Tasks.Parallel.ForEachAsync(packs, new ParallelOptions { MaxDegreeOfParallelism = 2 }, async (pack, _) =>
        {
            var response = await client.PutAsync($"/api/walls/{h.WallId}/scans/{begun.ScanId}/packs", new ByteArrayContent(ScanPackBytes.Build(pack, files)));
            response.EnsureSuccessStatusCode();
        });
        watch.Stop();
        await FinishAsync(s, h, begun.ScanId, files);
        return (watch.Elapsed, names.Count);
    }

    /// <summary>Sends the rest and commits, so the scan no longer counts as an open upload.</summary>
    private static async Task FinishAsync(ScanScenario s, WallTestHarness h, Guid scanId, Dictionary<string, byte[]> files)
    {
        await s.PutMissingAsync(await s.Service.GetAsync(h.WallId, scanId, CancellationToken.None), files);
        await s.Service.CommitAsync(h.WallId, scanId, CancellationToken.None);
    }

    private static async Task<(TimeSpan Elapsed, int Files)> DiskOnlyAsync()
    {
        var folder = Path.Combine(Path.GetTempPath(), "scan-bench-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var data = BenchPackage.Bytes(100_000, 7);
        var watch = Stopwatch.StartNew();
        await System.Threading.Tasks.Parallel.ForEachAsync(
            Enumerable.Range(0, Count), new ParallelOptions { MaxDegreeOfParallelism = Parallel }, async (i, ct) =>
            {
                var part = Path.Combine(folder, $"f{i}.png.part");
                await using (var file = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                {
                    await CapturePackageFiles.CopyHashedAsync(new MemoryStream(data), file, data.Length, ct);
                }

                File.Move(part, Path.Combine(folder, $"f{i}.png"));
            });
        watch.Stop();
        Directory.Delete(folder, recursive: true);
        return (watch.Elapsed, Count);
    }

    /// <summary>The database commands one PUT runs (one at a time, so none overlap).</summary>
    private static async Task<string> CommandsPerPutAsync(ScanScenario s, WallTestHarness h)
    {
        var (manifest, files) = BenchPackage.Build(h.WallId, 200);
        var begun = await s.Service.BeginAsync(h.WallId, manifest, CancellationToken.None);
        var names = begun.Missing.Where(n => n.StartsWith("depth/", StringComparison.Ordinal)).Take(100).ToList();
        using var counter = new CommandCounter();
        foreach (var name in names)
        {
            await s.PutAsync(begun.ScanId, name, files[name]);
        }

        counter.Dispose();
        await FinishAsync(s, h, begun.ScanId, files);
        return $"database commands per PUT: {(double)counter.Count / names.Count:F1} ({string.Join(", ", counter.Kinds(names.Count))})";
    }
}
