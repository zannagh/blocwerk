using Blocwerk.Core.Capture.FollowUp;
using Blocwerk.Core.Capture.ScanImport;
using Blocwerk.Core.Capture.ScanImport.Viewer;
using Blocwerk.Core.Compute;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Capture;

/// <summary>DI registration of the in-app glyph capture and the compute job clients.</summary>
public static class CaptureServices
{
    public static IServiceCollection AddWallCapture(this IServiceCollection services)
    {
        ComputeJobClientFactory.Register(services);
        services.AddSingleton<ICaptureFileStore, FileSystemCaptureFileStore>();
        services.AddSingleton<ICaptureVideoFrameExtractor, CaptureVideoFrameExtractor>();
        services.AddSingleton<ICapturePhotoConverter, HeifCapturePhotoConverter>();
        services.AddSingleton(sp => WallCapturePipelineOptions.Bind(sp.GetService<IConfiguration>()));
        services.AddSingleton(_ => new CaptureVideoUploadSlots());

        // Single-instance app: one in-memory queue and ONE worker; the row status is the durable truth
        // and the worker re-enqueues unfinished captures on start (see WallCaptureWorker).
        services.AddSingleton<WallCaptureQueue>();
        services.AddSingleton<WallCaptureProcessor>();

        // The post-capture chain: what a live model does for the wall's existing holds (see CaptureFollowUpChain).
        services.AddSingleton<CaptureFollowUpChain>();
        services.AddScoped<ICaptureFollowUpStep, PlaceHoldsFollowUpStep>();
        services.AddScoped<ICaptureFollowUpStep, RefineFootprintsFollowUpStep>();
        services.AddScoped<ICaptureFollowUpStep, DetectVolumesFollowUpStep>();
        services.AddScoped<ICaptureFollowUpStep, SuggestHoldLinksFollowUpStep>();
        services.AddScoped<ICaptureFollowUpStep, MeasureProtrusionFollowUpStep>();
        services.AddScoped<ICaptureFollowUpStep, FindHoldProposalsFollowUpStep>();
        services.AddScoped<ICaptureFollowUpStep, CoverageReportFollowUpStep>();
        services.AddScoped<Coverage.ICaptureCoverageService, Coverage.CaptureCoverageService>();

        // The slow after-completion steps run beside the capture worker, so the next capture never waits for them.
        services.AddSingleton<AfterCompletionQueue>();
        services.AddHostedService<AfterCompletionWorker>();

        // Corrections of the active model (new model versions) and the chain re-run on the corrected version.
        services.AddSingleton<Corrections.CorrectionFollowUpQueue>();
        services.AddHostedService<Corrections.CorrectionFollowUpWorker>();
        services.AddScoped<Corrections.IWallGeometryCorrectionService, Corrections.WallGeometryCorrectionService>();

        // 3D runners: GPU machines that pull the photo-real training (see GpuJobQueue).
        services.AddSingleton(sp => Runners.GpuRunnerOptions.Bind(sp.GetService<IConfiguration>()));
        services.AddSingleton<Runners.GpuJobSignal>();
        services.AddSingleton<Runners.IOnDemandComputeLauncher, Runners.NoOnDemandComputeLauncher>();
        Runners.RunnerWakeServices.Register(services);
        services.AddSingleton<Runners.GpuJobQueue>();
        services.AddHostedService<Runners.GpuJobSweepWorker>();

        // Hold recognition jobs for the instance runner and external runners (runner protocol 1.2, see RecognitionQueue).
        services.AddSingleton(sp => Recognition.RecognitionQueueOptions.Bind(sp.GetService<IConfiguration>()));
        services.AddSingleton<Recognition.RecognitionWaiters>();
        services.AddSingleton<Recognition.RecognitionClaimants>();
        services.AddSingleton<Recognition.RecognitionQueue>();
        services.AddHostedService<Recognition.RecognitionSweepWorker>();
        services.AddSingleton<Recognition.RecognitionModelCatalog>();

        // The deployment's own 3D runner, before the instance runner (see DeploymentRunnerRegistration).
        services.AddSingleton(sp => Runners.DeploymentRunnerOptions.Bind(sp.GetService<IConfiguration>()));
        services.AddHostedService<Runners.DeploymentRunnerRegistration>();
        services.AddHostedService<Recognition.InstanceRunnerRegistration>();
        services.AddSingleton<Runners.RunnerClaimDispatcher>();

        // The hold proposal search's detection on a runner that finds holds (the app detects itself without one).
        services.AddSingleton<Runners.RunnerHoldDetection>();
        services.AddSingleton<Recognition.Remote.QueuedCaptureHoldDetection>();

        // Photo-real previews a runner uploads while it trains: installed beside the capture worker (GpuPreviewWorker).
        services.AddSingleton<Runners.GpuPreviewQueue>();
        services.AddHostedService<GpuPreviewWorker>();
        services.AddScoped<Runners.IGpuRunnerService, Runners.GpuRunnerService>();
        services.AddScoped<Runners.IGpuRunnerOverviewService, Runners.GpuRunnerOverviewService>();
        services.AddSingleton<Runners.SplatQualityOffer>();

        services.AddHostedService<WallCaptureWorker>();

        // Rendering a finished capture's wall textures again, beside the capture worker (see WallTextureRerenderWorker).
        services.AddSingleton<WallTextureRerenderQueue>();
        services.AddHostedService<WallTextureRerenderWorker>();

        // Solving a finished capture's model again from its photos, beside the capture worker (see WallModelResolveWorker).
        services.AddSingleton<WallModelResolveQueue>();
        services.AddHostedService<WallModelResolveWorker>();
        services.AddScoped<IWallCaptureService, WallCaptureService>();
        services.AddScoped<ICapturePanelPhotoService, CapturePanelPhotoService>();

        // Replaying a finished capture on another instance without training (app admins; see CapturePackageService).
        services.AddScoped<Replay.ICapturePackageService, Replay.CapturePackageService>();
        services.AddScoped<Scan.IWallScanService, Scan.WallScanService>();
        services.AddScoped<Scan.Processing.IWallScanProcessService, Scan.Processing.WallScanProcessService>();
        services.AddScoped<Scan.Processing.ScanResultImporter>();
        services.AddSingleton<Scan.Processing.ScanResultHandoff>();
        services.AddHostedService<Scan.Processing.ScanResultImportWorker>();
        services.AddSingleton(sp => Scan.ScanUploadOptions.Bind(sp.GetService<IConfiguration>()));
        services.AddSingleton(sp => Retention.ScanRetentionOptions.Bind(sp.GetService<IConfiguration>()));
        services.AddSingleton<Retention.ScanRetention>();
        services.AddScoped<Scan.IWallUpdateModeService, Scan.WallUpdateModeService>();

        // The progress read model of every long-running job, its API/UI service and its telemetry (see JobProgressReader).
        services.AddSingleton<Replay.CaptureImportProgress>();
        services.AddSingleton<Jobs.IJobProgressReader, Jobs.JobProgressReader>();
        services.AddScoped<Jobs.IJobProgressService, Jobs.JobProgressService>();
        services.AddHostedService<Jobs.JobTelemetryCollector>();

        // Retention: stale drafts, expired photos and files no row references (see WallCaptureSweeper).
        services.AddSingleton<WallCaptureSweeper>();
        services.AddHostedService<WallCaptureSweepWorker>();

        // Level-of-detail ladders of photo-real scenes stored before the ladder existed.
        services.AddSingleton<SplatLodBackfill>();
        services.AddHostedService(sp => sp.GetRequiredService<SplatLodBackfill>());

        // Sharpness of capture photos stored unscored, or with the 0 every photo got before the scorer read colour JPEGs.
        services.AddSingleton<CapturePhotoSharpnessBackfill>();
        services.AddHostedService(sp => sp.GetRequiredService<CapturePhotoSharpnessBackfill>());

        // Experimental: the scan pipeline import and the model-export seed (reached only by development endpoints).
        services.AddScoped<ScanPipelineImporter>();
        services.AddScoped<ScanUpdateImporter>();
        services.AddScoped<ScanViewerImporter>();
        services.AddScoped<ScanPointCloud>();
        services.AddScoped<WallModelExportSeeder>();
        return services;
    }
}
