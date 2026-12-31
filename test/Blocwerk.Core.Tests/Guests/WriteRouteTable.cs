// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Services;
using Blocwerk.Web;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Guests;

/// <summary>
/// Every route of the app that writes: the API-key surface table of <see cref="ApiSurfaceAuthorizationTests"/> (all
/// controllers) plus the minimal write routes it leaves out.
/// </summary>
internal static class WriteRouteTable
{
    private static readonly string[] ReadMethods = ["GET", "HEAD", "OPTIONS"];

    /// <summary>The source files that map a minimal write route; a new one must join this table.</summary>
    public static readonly string[] MappingFiles =
    [
        "BetaVideoUploadEndpoint.cs", "CaptureVideoUploadEndpoint.cs", "ChangeJournalDevEndpoints.cs",
        "DemoAdminEndpoints.cs", "DevScanImportEndpoints.cs", "DevWallUpdateEndpoints.cs", "PhotoRealDiagnosticsEndpoints.cs", "RunnerApiEndpoints.cs",
        "StorageProbeEndpoints.cs", "TrainingGuestAnswerEndpoints.cs", "WallAccessRequestEndpoints.cs", "WallRefreshUploadEndpoint.cs",
        "WallScanEndpoints.cs", "WallScanProcessEndpoints.cs",
        "WallTrainingEndpoints.cs",
    ];

    public static IReadOnlyList<(string Method, RouteEndpoint Endpoint)> All() =>
        ApiSurfaceAuthorizationTests.AllEndpoints()
            .Concat(Extra())
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])
                .Where(m => !ReadMethods.Contains(m))
                .Select(m => (m, e)))
            .DistinctBy(x => (x.m, x.e.RoutePattern.RawText))
            .ToList();

    // Runner (its own key, no user) and the development-only routes are left out: they act for no wall member.
    private static IEnumerable<RouteEndpoint> Extra()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton(Substitute.For<Blocwerk.Core.Capture.Scan.IWallScanService>());
        builder.Services.AddSingleton(Substitute.For<Blocwerk.Core.Capture.Scan.Processing.IWallScanProcessService>());

        // Only so the minimal handlers' parameters read as services; nothing is ever resolved.
        builder.Services.AddSingleton(Substitute.For<IBetaVideoService>());
        builder.Services.AddSingleton(Substitute.For<IBetaVideoStorage>());
        builder.Services.AddSingleton<BetaVideoQuota>(_ => null!);
        builder.Services.AddSingleton(Substitute.For<Blocwerk.Core.WallTraining.ITrainingProjectService>());
        builder.Services.AddSingleton(new Blocwerk.Core.Configuration.BlocwerkSettings());
        var app = builder.Build();
        app.MapWallScans();
        app.MapWallScanProcessing();
        app.MapStorageProbe();
        app.MapPhotoRealDiagnostics();
        app.MapBetaVideoUpload();
        app.MapWallTraining();
        return ((IEndpointRouteBuilder)app).DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>();
    }
}
