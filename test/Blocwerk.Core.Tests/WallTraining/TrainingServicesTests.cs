// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.WallTraining;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Wall Training's registrations resolve with the app's lifetimes: the database factory is per request there.</summary>
public sealed class TrainingServicesTests
{
    [Fact]
    public void TheServicesAndBackgroundWork_Resolve()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(new BlocwerkSettings());
        services.AddSingleton<RootDbContextFactory>(new TestRootDbContextFactory(TestDbContextFactory.IsolatedDatabase()));
        services.AddScoped<IDbContextFactory<BlocwerkDbContext>>(_ => new TestDbContextFactory(TestDbContextFactory.IsolatedDatabase()));
        services.AddScoped(_ => Substitute.For<ICurrentUserService>());
        services.AddWallTraining();

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        Assert.NotEmpty(provider.GetServices<IHostedService>());
        using var scope = provider.CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ITrainingProjectService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ITrainingDraftService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<TrainingMergeSplitService>());
    }
}
