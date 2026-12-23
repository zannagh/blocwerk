// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Blocwerk.Core.Tests;

public class LoggingLevelsTests
{
    private const string Registry = LoggingLevels.Circuits + ".CircuitRegistry";

    public static TheoryData<string> Guarded => new(LoggingLevels.NeverBelowInformation);

    public static TheoryData<string> GuardedTypes =>
        new(LoggingLevels.NeverBelowInformation.Where(c => c != LoggingLevels.KestrelBadRequests));

    [Fact]
    public void TheEnvironment_WinsOverTheDefaults()
    {
        var levels = LoggingLevels.Resolve(Configured((Registry, "Debug"), ("Blocwerk.Web", "Debug"), ("Bad", "loud")));

        Assert.Equal(LogEventLevel.Debug, levels[Registry]);
        Assert.Equal(LogEventLevel.Debug, levels["Blocwerk.Web"]);
        Assert.False(levels.ContainsKey("Bad"));
        Assert.Equal(LogEventLevel.Warning, levels[LoggingLevels.Circuits]);
        Assert.Equal(LogEventLevel.Information, levels["Default"]);
    }

    [Fact]
    public void WithoutConfiguration_TheCircuitRegistryLogsWarningsOnly() =>
        Assert.Equal(LogEventLevel.Warning, LowestLevel(Registry));

    [Theory]
    [MemberData(nameof(Guarded))]
    public void AGuardedCategory_StaysAtInformation_WhateverIsConfigured(string category)
    {
        var parent = category[..category.LastIndexOf('.')];

        Assert.Equal(LogEventLevel.Information, LowestLevel(category, (category, "Debug")));
        Assert.Equal(LogEventLevel.Information, LowestLevel(category, (category, "Trace")));
        Assert.Equal(LogEventLevel.Information, LowestLevel(category, (parent, "Trace")));
        Assert.Equal(LogEventLevel.Information, LowestLevel(category + ".Below", (category + ".Below", "Debug")));
    }

    [Theory]
    [MemberData(nameof(Guarded))]
    public void AGuardedCategory_StaysAtInformation_WhenANameIsWrittenWithSpaces(string category)
    {
        var parent = category[..category.LastIndexOf('.')];

        Assert.Equal(LogEventLevel.Information, LowestLevel(category, (parent + " ", "Debug")));
        Assert.Equal(LogEventLevel.Information, LowestLevel(category, (" " + category + " ", "Debug")));
    }

    [Fact]
    public void ABlankName_IsIgnored() =>
        Assert.Equal(LogEventLevel.Information, LowestLevel("Blocwerk.Web", (" ", "Debug")));

    [Theory]
    [MemberData(nameof(Guarded))]
    public void AGuardedCategory_CanStillBeQuieter(string category)
    {
        Assert.Equal(LogEventLevel.Warning, LowestLevel(category));
        Assert.Equal(LogEventLevel.Error, LowestLevel(category, (category, "Error")));
    }

    [Fact]
    public void TheNeighboursOfAGuardedCategory_AreLeftAsConfigured()
    {
        Assert.Equal(LogEventLevel.Debug, LowestLevel(Registry, (LoggingLevels.Circuits, "Debug")));
        Assert.Equal(
            LogEventLevel.Debug,
            LowestLevel("Microsoft.AspNetCore.Components.Server.ComponentHubOther", ("Microsoft.AspNetCore", "Debug")));
    }

    /// <summary>A category is a type's full name: one the framework renames would no longer be guarded.</summary>
    [Theory]
    [MemberData(nameof(GuardedTypes))]
    public void AGuardedCategory_IsATypeOfTheFramework(string category)
    {
        var assemblies = new[]
        {
            typeof(CircuitOptions).Assembly,
            typeof(MvcOptions).Assembly,
            typeof(HubOptions).Assembly,
            typeof(RequestDelegateFactory).Assembly,
        };

        Assert.Contains(assemblies, a => a.GetType(category) is not null || a.GetType(category + "`1") is not null);
    }

    private static IConfiguration Configured(params (string Category, string Level)[] levels) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(levels.ToDictionary(l => "Logging:LogLevel:" + l.Category, l => (string?)l.Level))
            .Build();

    /// <summary>The lowest level a real logger set up by <see cref="LoggingLevels.Apply"/> writes for a category.</summary>
    private static LogEventLevel LowestLevel(string category, params (string Category, string Level)[] levels)
    {
        using var logger = LoggingLevels.Apply(new LoggerConfiguration(), Configured(levels)).CreateLogger();
        var categoryLogger = logger.ForContext(Constants.SourceContextPropertyName, category);
        return Enum.GetValues<LogEventLevel>().Order().First(categoryLogger.IsEnabled);
    }
}
