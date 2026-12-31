// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Demo;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// Free text, JSON and times are where a person hides in a row: a note, a name, a descriptor, the minute somebody
/// climbed. Every such column of a table the demo copies (<see cref="DemoWallCopyPlan.Copied"/>) is pinned here as
/// either copied or left behind, so a new one fails until somebody decides, and a copied time must be one the copy
/// cuts to a shifted day (<see cref="DemoDates"/>).
/// </summary>
public sealed class DemoWallCopyColumnTests
{
    /// <summary>Text and JSON columns the copy takes over: shapes, colours, grades, settings and measured geometry.</summary>
    private static readonly string[] CopiedText =
    [
        "Wall.Name", "Wall.PhotoContentType", "Wall.BorderPoints",
        "WallSegment.Name", "WallSegment.Points", "WallStyle.Name", "WallStyle.NormalizedName",
        "WallHoldType.Name", "WallHoldType.NormalizedName", "WallPanel.PhotoContentType",
        "Hold.ShapePoints", "Hold.ShapeControlPoints", "Hold.ShapeHoles", "Hold.Color", "Hold.FacetId",
        "Hold.MetricSource", "Hold.FootprintMm", "Hold.ProtrusionMm", "Hold.VolumePlacementJson",
        "Boulder.Name", "Boulder.Grade", "Boulder.LapGrades", "Boulder.FootColorOnly",

        // The 3D and scan view: geometry, frames, cameras and the names of the stored files the demo shares.
        "WallGeometryModel.Json", "WallGeometryModel.Source", "WallGeometryTexture.FacetId", "WallGeometryTexture.StoredPath",
        "WallGeometryTexture.ContentType", "WallGeometryTexture.MaskStoredPath", "WallGeometryTexture.SourceMapStoredPath",
        "WallGeometrySplat.StoredPath", "WallGeometrySplat.MobileStoredPath", "WallGeometrySplat.LodLevelsJson",
        "WallGeometrySplat.FrameJson", "WallScanZoom.CameraJson", "WallScanFile.BoxJson", "WallScanFile.StoredPath",
        "WallScanFile.ContentType",
    ];

    /// <summary>Text and JSON columns left behind: free text, tokens (the demo has its own), staging, review state.</summary>
    private static readonly string[] LeftBehindText =
    [
        "Wall.Description", "Wall.StagedPhotoContentType", "Wall.ShareToken", "Wall.JoinToken",
        "WallPanel.StagedPhotoContentType",
        "Hold.Name", "Hold.ProposedColor", "Hold.DiscardReason", "Hold.FingerprintJson",
        "Boulder.CustomRule", "Boulder.HoldColor", "Boulder.KeptPoints", "Attempt.Notes", "WallGeometryModel.Notes", "WallGeometrySplat.UncleanedStoredPath",
    ];

    /// <summary>Times the copy takes over, each cut to a shifted day.</summary>
    private static readonly string[] BlurredTimes =
    [
        "HoldLink.CreatedAt", "Boulder.CreatedAt", "Boulder.PublishedAt", "Attempt.Timestamp",
        "BoulderRating.CreatedAt", "BoulderRating.UpdatedAt",
    ];

    /// <summary>Times not copied: the copy's own moment, or left empty on the demo.</summary>
    private static readonly string[] UncopiedTimes =
    [
        "Wall.CreatedAt", "Wall.StagedAt", "Wall.LastResetAt", "Wall.LookOverPendingSince", "Wall.LookOverCompletedAt",
        "Wall.DeploymentRunnerNoticeAt",
        "WallStyle.CreatedAt", "WallHoldType.CreatedAt", "WallPanel.StagedAt", "WallPanel.CreatedAt", "WallPanel.PhotoRemovedAt",
        "Boulder.ArchivedAt", "Boulder.SetOn", "BoulderSetter.CreatedAt", "WallGeometryModel.CreatedAt", "WallGeometryModel.RetiredAt",
        "WallGeometryModel.FilesRemovedAt", "WallGeometryTexture.CreatedAt", "WallGeometrySplat.CreatedAt",
        "WallScanMesh.CreatedAt", "WallScanZoom.CreatedAt",
    ];

    [Fact]
    public void EveryTextOrJsonColumnOfACopiedTable_IsDecided()
    {
        AssertDecided(Columns(IsTextOrJson), CopiedText, LeftBehindText);
    }

    [Fact]
    public void EveryTimeColumnOfACopiedTable_IsDecided()
    {
        AssertDecided(Columns(IsTime), BlurredTimes, UncopiedTimes);
    }

    private static void AssertDecided(List<string> model, string[] copied, string[] behind)
    {
        var decided = copied.Concat(behind).ToList();
        var problems = model.Except(decided)
            .Select(c => $"{c}: new; copy it in the demo copy or leave it behind, then list it here")
            .Concat(decided.Except(model).Select(c => $"{c}: listed here but not a column of a copied table"))
            .Concat(copied.Intersect(behind).Select(c => $"{c}: both copied and left behind"))
            .ToList();
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    private static List<string> Columns(Func<IReadOnlyPropertyBase, bool> pick)
    {
        using var db = ModelContext();
        return
        [
            .. DemoWallCopyPlan.Copied.Select(t => db.Model.FindEntityType(t)!).SelectMany(e =>
                e.GetProperties().Cast<IReadOnlyPropertyBase>()
                    .Concat(e.GetComplexProperties())
                    .Concat(e.GetNavigations().Where(n => n.TargetEntityType.IsOwned()))
                    .Where(pick)
                    .Select(p => $"{e.ClrType.Name}.{p.Name}")),
        ];
    }

    // Strings, and anything stored as JSON: lists, owned and complex types. Photos and hashes (byte[]) are not text.
    private static bool IsTextOrJson(IReadOnlyPropertyBase p) =>
        p is not IReadOnlyProperty || (!p.ClrType.IsValueType && p.ClrType != typeof(byte[]));

    private static bool IsTime(IReadOnlyPropertyBase p) =>
        p is IReadOnlyProperty && (Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType) is var t
        && (t == typeof(DateTimeOffset) || t == typeof(DateTime) || t == typeof(DateOnly) || t == typeof(TimeOnly));

    // The model only: no connection is opened.
    private static BlocwerkDbContext ModelContext() =>
        new(new DbContextOptionsBuilder<BlocwerkDbContext>().UseNpgsql("Host=unused").Options);
}
