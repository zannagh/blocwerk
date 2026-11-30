// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Capture.Scan;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>An interrupted recording the app finalised later: only it may come without a mesh, and only when it says so.</summary>
public class ScanManifestRecoveryTests
{
    private const string MeshName = "mesh/arkit.ply";

    private static readonly Guid WallId = Guid.NewGuid();

    [Fact]
    public void AMissingMesh_MarkedAsMissing_IsTaken()
    {
        var recovered = WithoutMesh() with { Recovery = new ScanRecovery(true) };

        Assert.Empty(ScanManifestValidator.Validate(recovered, WallId));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    public void AMissingMesh_NotMarkedAsMissing_IsRefused(bool? meshMissing)
    {
        var manifest = WithoutMesh() with { Recovery = new ScanRecovery(meshMissing) };

        AssertMeshRefused(manifest);
    }

    [Fact]
    public void AMissingMesh_WithoutRecovery_IsRefused() => AssertMeshRefused(WithoutMesh());

    [Fact]
    public void AMeshThatIsSent_IsStillChecked()
    {
        var (manifest, _) = ScanPackageBuilder.Build(WallId);

        AssertMeshRefused(manifest with { Mesh = new ScanMesh(null), Recovery = new ScanRecovery(true) });
    }

    [Fact]
    public void AListedMeshFile_ThatTheRecoveredManifestDoesNotUse_IsRefused()
    {
        var (manifest, _) = ScanPackageBuilder.Build(WallId);

        var problems = ScanManifestValidator.Validate(manifest with { Mesh = null, Recovery = new ScanRecovery(true) }, WallId);

        Assert.Contains($"files lists {MeshName}, but nothing", Assert.Single(problems), StringComparison.Ordinal);
    }

    [Fact]
    public void ARecoveredPackage_IsStillCheckedForEverythingElse()
    {
        var recovered = WithoutMesh() with { Recovery = new ScanRecovery(true), Frames = [], StartedAt = null };

        var problems = ScanManifestValidator.Validate(recovered, WallId);

        Assert.Contains(problems, p => p.StartsWith("frames must hold", StringComparison.Ordinal));
        Assert.Contains("startedAt is missing.", problems);
    }

    [Fact]
    public void TheAppsRecoveryJson_ReadsIntoTheManifest()
    {
        const string json = """
            {"recovery":{"recoveredAt":"2026-11-30T10:00:00Z","reason":"interrupted","meshMissing":true,
             "framesFromJournal":120,"framesDropped":3}}
            """;

        var m = JsonSerializer.Deserialize<ScanManifest>(json, CapturePackageFiles.Json)!;

        Assert.True(m.Recovery!.MeshMissing);
        Assert.Null(m.Mesh);
    }

    private static ScanManifest WithoutMesh()
    {
        var (manifest, _) = ScanPackageBuilder.Build(WallId);
        return manifest with { Mesh = null, Files = manifest.Files!.Where(f => f.Name != MeshName).ToList() };
    }

    private static void AssertMeshRefused(ScanManifest manifest) =>
        Assert.Contains(ScanManifestValidator.Validate(manifest, WallId), p => p.StartsWith("mesh.file", StringComparison.Ordinal));
}
