// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>Which waker the app gets from its settings: none unless waking is on with an https hook (or plain http allowed).</summary>
public class RunnerWakeServicesTests
{
    [Fact]
    public async Task WakingOff_GivesTheWakerThatDoesNothing_AndCallsNothing()
    {
        var hook = new FakeWakeHookHandler();
        using var services = Build(hook, null, ("Enabled", "false"), ("Url", "https://wake.test/hook"));

        var waker = services.GetRequiredService<IRunnerWaker>();
        await waker.WakeAsync(3, "process-scan", CancellationToken.None);
        await waker.SweepAsync(new RunnerWakeFacts(null, 3, false), CancellationToken.None);

        Assert.IsType<NoRunnerWaker>(waker);
        Assert.False(waker.Wakes(GpuJobKind.ProcessScan));
        Assert.Empty(hook.Calls);
    }

    [Theory]
    [InlineData("https://wake.test/hook", null, true)]
    [InlineData("http://wake.internal/hook", null, false)]
    [InlineData("http://wake.internal/hook", "true", true)]
    [InlineData("not a url", null, false)]
    public void AnEnabledWake_NeedsAnHttpsHook_OrPlainHttpAllowed(string url, string? allowHttp, bool wakes)
    {
        using var harness = new WallTestHarness();
        using var services = Build(new FakeWakeHookHandler(), harness, ("Enabled", "true"), ("Url", url), ("AllowHttp", allowHttp));

        var waker = services.GetRequiredService<IRunnerWaker>();

        Assert.Equal(wakes, waker is HttpRunnerWaker);
        Assert.Equal(wakes, waker.Wakes(GpuJobKind.ProcessScan));
    }

    private static ServiceProvider Build(FakeWakeHookHandler hook, WallTestHarness? harness, params (string Key, string? Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Where(s => s.Value is not null).Select(s => KeyValuePair.Create($"Blocwerk:Runners:Wake:{s.Key}", s.Value)))
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton(new BlocwerkSettings());
        if (harness is not null)
        {
            services.AddSingleton(harness.RootContextFactory);
        }

        RunnerWakeServices.Register(services);
        services.AddHttpClient(RunnerWakeHook.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => hook);
        return services.BuildServiceProvider();
    }
}
