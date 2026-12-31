// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.OwnRunners;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Runners;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Recognition.Remote;

/// <summary>
/// <c>RECOGNITION__MODE</c> in the app's services: with <c>inprocess</c> (the default) and runners off nothing changes.
/// Otherwise hold detection, markers, presence, the overlap pass, hold outlines and texture
/// matching can go through the queue, each wrapping the in-process service it replaces (the fallback). In <c>inprocess</c>
/// mode they do so only for a wall whose own runner is online.
/// </summary>
public static class RecognitionModeServices
{
    /// <summary>Wraps the recognition services; call it after the hold detection services are registered.</summary>
    public static IHostApplicationBuilder UseRecognitionMode(this IHostApplicationBuilder builder)
    {
        GuardOwnRunnersOnly(builder.Services);
        if (RecognitionQueueOptions.Bind(builder.Configuration).Mode == RecognitionMode.InProcess
            && Runners.GpuRunnerOptions.Bind(builder.Configuration).Mode == Runners.GpuRunnerMode.Off)
        {
            return builder;
        }

        var services = builder.Services;
        services.AddSingleton<RecognitionCaller>();
        Decorate<IHoldDetectionService>(services, (sp, inner) => new QueuedHoldDetectionService(
            inner, sp.GetRequiredService<RecognitionCaller>(), sp.GetRequiredService<RunnerHoldDetection>(), sp.GetRequiredService<BlocwerkSettings>().HoldDetection));
        Decorate<IMarkerDetectionService>(services, (sp, inner) => new QueuedMarkerDetectionService(inner, sp.GetRequiredService<RecognitionCaller>(), sp.GetService<IImageRecognitionGate>()));
        Decorate<IHoldPresenceProbe>(services, (sp, inner) => new QueuedHoldPresenceProbe(inner, sp.GetRequiredService<RecognitionCaller>(), sp.GetService<IImageRecognitionGate>()));
        Decorate<IHoldOverlapMatcher>(services, (sp, inner) => new QueuedHoldOverlapMatcher(inner, sp.GetRequiredService<RecognitionCaller>(), sp.GetService<IImageRecognitionGate>()));
        Decorate<IHoldOutlineBatch>(services, (sp, inner) => new QueuedHoldOutlineBatch(
            inner, sp.GetRequiredService<RecognitionCaller>(), sp.GetRequiredService<ILogger<QueuedHoldOutlineBatch>>(), sp.GetService<RecognitionClaimants>()));
        Decorate<IPhotoTextureMatcher>(services, (sp, inner) => new QueuedPhotoTextureMatcher(inner, sp.GetRequiredService<RecognitionCaller>()));
        return builder;
    }

    /// <summary>Wraps the in-process services first, so the queued ones fall back through the guard too.</summary>
    private static void GuardOwnRunnersOnly(IServiceCollection services)
    {
        services.AddSingleton<OwnRunnersOnlyGate>();
        Decorate<IHoldDetectionService>(services, (sp, inner) => new GuardedHoldDetection(inner, sp.GetRequiredService<OwnRunnersOnlyGate>()));
        Decorate<IMarkerDetectionService>(services, (sp, inner) => new GuardedMarkerDetection(inner, sp.GetRequiredService<OwnRunnersOnlyGate>()));
        Decorate<IHoldPresenceProbe>(services, (sp, inner) => new GuardedHoldPresenceProbe(inner, sp.GetRequiredService<OwnRunnersOnlyGate>()));
        Decorate<IHoldOverlapMatcher>(services, (sp, inner) => new GuardedHoldOverlapMatcher(inner, sp.GetRequiredService<OwnRunnersOnlyGate>()));
        Decorate<IHoldOutlineBatch>(services, (sp, inner) => new GuardedHoldOutlineBatch(inner, sp.GetRequiredService<OwnRunnersOnlyGate>()));
        Decorate<IPhotoTextureMatcher>(services, (sp, inner) => new GuardedPhotoTextureMatcher(inner, sp.GetRequiredService<OwnRunnersOnlyGate>()));
        Decorate<IHoldOutlineService>(services, (sp, inner) => new GuardedHoldOutlineService(inner, sp.GetRequiredService<OwnRunnersOnlyGate>()));
        Decorate<IImageAlignmentService>(services, (sp, inner) => new GuardedImageAlignment(inner, sp.GetRequiredService<OwnRunnersOnlyGate>()));
    }

    private static void Decorate<T>(IServiceCollection services, Func<IServiceProvider, T, T> wrap)
        where T : class
    {
        if (services.LastOrDefault(d => d.ServiceType == typeof(T)) is not { } inner)
        {
            return;
        }

        services.Remove(inner);
        services.Add(ServiceDescriptor.Describe(typeof(T), sp => wrap(sp, (T)Create(sp, inner)), inner.Lifetime));
    }

    private static object Create(IServiceProvider sp, ServiceDescriptor descriptor) =>
        descriptor.ImplementationInstance
        ?? descriptor.ImplementationFactory?.Invoke(sp)
        ?? ActivatorUtilities.CreateInstance(sp, descriptor.ImplementationType!);
}
