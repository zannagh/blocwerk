// <copyright file="RefreshServices.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Refresh.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Refresh;

/// <summary>DI registration of "Update panels + 3D".</summary>
public static class RefreshServices
{
    public static IServiceCollection AddWallRefresh(this IServiceCollection services)
    {
        services.AddSingleton<WallRefreshQueue>();
        services.AddSingleton(_ => new WallRefreshLocks());
        services.AddSingleton<PanelPhotoPicker>();
        services.AddSingleton<ICaptureVideoJoiner, CaptureVideoJoiner>();
        services.AddSingleton<IWallRefreshActorFactory, ScopedWallRefreshActorFactory>();
        services.AddSingleton<MatchedSessionCache>();
        services.AddSingleton(sp => UpdateDiagnosticsSettings.Bind(sp.GetService<IConfiguration>(), sp.GetService<BlocwerkSettings>()));
        services.AddScoped<UpdateDiagnosticsReader>();
        services.AddSingleton<WallRefreshProcessor>();
        services.AddScoped<Review.IUpdateReviewService, Review.UpdateReviewService>();
        services.AddHostedService<WallRefreshWorker>();
        services.AddScoped<IWallRefreshService, WallRefreshService>();
        return services;
    }
}
