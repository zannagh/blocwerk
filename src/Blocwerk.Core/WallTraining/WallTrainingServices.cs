// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.WallTraining;

public static class WallTrainingServices
{
    public static IServiceCollection AddWallTraining(this IServiceCollection services)
    {
        services.AddSingleton(sp => TrainingFileStore.For(sp.GetRequiredService<BlocwerkSettings>()));
        services.AddSingleton<TrainingImageIntake>();
        services.AddSingleton<TrainingQuota>();
        services.AddSingleton<TrainingUploadSlots>();
        services.AddSingleton<TrainingFileSweep>();
        services.AddSingleton<TrainingGuestService>();
        services.AddSingleton<Bundles.TrainingConfirmLimit>();
        services.AddHostedService<TrainingFileSweeper>();
        services.AddScoped<TrainingGate>();
        services.AddScoped<ITrainingAccessService, TrainingAccessService>();
        services.AddScoped<ITrainingProjectService, TrainingProjectService>();
        services.AddScoped<ITrainingDraftService, TrainingDraftService>();
        services.AddScoped<Bundles.ITrainingBundleService, Bundles.TrainingBundleService>();
        services.AddSingleton(sp => new Bundles.TrainingReviewCache(sp.GetService<TimeProvider>()));
        services.AddScoped<Bundles.ITrainingReviewService, Bundles.TrainingReviewService>();
        services.AddScoped<Walls.ITrainingPanelNotice, Walls.TrainingPanelNotice>();
        services.AddScoped<Export.ITrainingExportService, Export.TrainingExportService>();
        services.AddScoped<TrainingDraftWriter>();
        services.AddScoped<Walls.ITrainingWallConsentService, Walls.TrainingWallConsentService>();
        services.AddScoped<Walls.TrainingWallPhotoStore>();
        services.AddScoped<Walls.ITrainingWallPhotoService, Walls.TrainingWallPhotoService>();
        // The web's page keeps its own undo steps; the app's requests share the bounded store.
        services.AddTransient(sp => new TrainingMergeSplitService(sp.GetRequiredService<TrainingDraftWriter>()));
        services.AddSingleton(sp => new TrainingMergeSplitUndo(sp.GetService<TimeProvider>()));
        services.AddSingleton<TrainingDetectionRunner>();
        services.AddSingleton<TrainingDetectionQueue>();
        services.AddSingleton<ITrainingDetectionQueue>(sp => sp.GetRequiredService<TrainingDetectionQueue>());
        services.AddHostedService(sp => sp.GetRequiredService<TrainingDetectionQueue>());
        return services;
    }
}
