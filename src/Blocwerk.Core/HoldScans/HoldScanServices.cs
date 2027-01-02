// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.HoldScans;

/// <summary>Registers hold scans.</summary>
public static class HoldScanServices
{
    public static IServiceCollection AddHoldScans(this IServiceCollection services)
    {
        services.AddSingleton<IHoldScanStore, DiskHoldScanStore>();
        services.AddSingleton<HoldScanFolders>();
        services.AddSingleton<HoldScanRemover>();
        services.AddSingleton<HoldScanRecovery>();
        services.AddScoped<HoldScanService>();
        services.AddHostedService<HoldScanUpkeepWorker>();
        return services;
    }
}
