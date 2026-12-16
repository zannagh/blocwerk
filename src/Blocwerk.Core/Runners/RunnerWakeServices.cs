// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Runners;

/// <summary>DI registration of the scan computer's wake: the hook when <c>RUNNERS__WAKE__ENABLED</c> is on with a URL, else nothing.</summary>
public static class RunnerWakeServices
{
    public static void Register(IServiceCollection services)
    {
        services.AddSingleton(sp => RunnerWakeOptions.Bind(sp.GetService<IConfiguration>()));
        services.AddHttpClient(RunnerWakeHook.HttpClientName);
        services.AddSingleton<IRunnerWaker>(sp =>
        {
            var options = sp.GetRequiredService<RunnerWakeOptions>();
            if (!options.Active)
            {
                return new NoRunnerWaker();
            }

            var hook = new RunnerWakeHook(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(RunnerWakeHook.HttpClientName),
                options,
                sp.GetRequiredService<BlocwerkSettings>().Server.Url,
                sp.GetRequiredService<ILogger<RunnerWakeHook>>());
            return new HttpRunnerWaker(
                sp.GetRequiredService<RootDbContextFactory>(), options, hook, sp.GetRequiredService<ILogger<HttpRunnerWaker>>());
        });
    }
}
