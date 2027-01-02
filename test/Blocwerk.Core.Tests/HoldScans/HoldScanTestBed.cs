// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldScans;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.HoldScans;

/// <summary>A harness with a hold scan store of its own on disk, and scans seeded into both.</summary>
public sealed class HoldScanTestBed : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "blocwerk-hold-scan-tests", Guid.NewGuid().ToString("N"));

    public HoldScanTestBed(PostgresTestDatabase? postgres = null, bool enabled = true)
    {
        Harness = new WallTestHarness(postgres);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Blocwerk:WallImage:StoragePath"] = directory,
                ["Blocwerk:HoldScans:Enabled"] = enabled.ToString(),
            })
            .Build();
        var settings = new BlocwerkSettings(configuration);
        Store = new DiskHoldScanStore(settings);
        Folders = new HoldScanFolders(Harness.RootContextFactory, Store);
        Remover = RemoverOver(Store);
        Recovery = new HoldScanRecovery(Harness.RootContextFactory, Store, Folders, settings, NullLogger<HoldScanRecovery>.Instance);
    }

    public WallTestHarness Harness { get; }

    public DiskHoldScanStore Store { get; }

    public HoldScanFolders Folders { get; }

    public HoldScanRemover Remover { get; }

    public HoldScanRecovery Recovery { get; }

    /// <summary>Where the scans' folders are.</summary>
    public string Root => Path.Combine(directory, "hold-scans");

    public HoldScanRemover RemoverOver(IHoldScanStore store) =>
        new(Harness.RootContextFactory, new HoldScanFolders(Harness.RootContextFactory, store), store, NullLogger<HoldScanRemover>.Instance);

    public HoldScanService Service(IKioskContext? kiosk = null, IApiKeySessionContext? apiKey = null) =>
        new(Harness.DbContextFactory, Harness.CurrentUser, Remover, kiosk, apiKey);

    public async Task<User> AddUserAsync(string name)
    {
        var user = new User { Identifier = $"{name}@test", DisplayName = name };
        await using var db = Harness.CreateContext();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    /// <summary>A scan as an upload leaves it: the row, and for a complete one its files and record.</summary>
    public async Task<HoldScan> SeedAsync(
        Guid userId, Guid? id = null, HoldScanStatus status = HoldScanStatus.Complete,
        string name = "Jug", DateTimeOffset? completedAt = null)
    {
        var zip = new byte[] { 1, 2, 3, 4, 5 };
        var scan = new HoldScan
        {
            UserId = userId,
            Id = id ?? Guid.NewGuid(),
            Name = name,
            Way = "photos",
            CreatedAt = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero),
            CompletedAt = status == HoldScanStatus.Complete
                ? completedAt ?? new DateTimeOffset(2026, 12, 1, 11, 0, 0, TimeSpan.Zero)
                : null,
            Status = status,
            Bytes = zip.Length + 1,
            Sha256 = SHA256.HashData(zip),
            ModelSha256 = SHA256.HashData([9]),
        };
        await using (var db = Harness.CreateContext())
        {
            db.HoldScans.Add(scan);
            await db.SaveChangesAsync();
        }

        await Store.PutAsync(scan.Folder!.Value, HoldScanFile.Scan, new MemoryStream(zip), default);
        await Store.PutAsync(scan.Folder!.Value, HoldScanFile.ModelUsdz, new MemoryStream([9]), default);
        if (status == HoldScanStatus.Complete)
        {
            HoldScanRecordFile[] files =
            [
                new("scan.zip", zip.Length, Convert.ToHexStringLower(scan.Sha256!)),
                new("model.usdz", 1, Convert.ToHexStringLower(scan.ModelSha256!)),
            ];
            await HoldScanRecords.WriteAsync(Folders, scan.Folder!.Value, HoldScanRecords.Of(scan, files), default);
        }

        return scan;
    }

    public async Task<List<HoldScan>> RowsAsync()
    {
        await using var db = Harness.CreateContext();
        return await db.HoldScans.AsNoTracking().ToListAsync();
    }

    public bool HasFolder(Guid folder) => Directory.Exists(Path.Combine(Root, folder.ToString("N")));

    public void Dispose()
    {
        Harness.Dispose();
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
