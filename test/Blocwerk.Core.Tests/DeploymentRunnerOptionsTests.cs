// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Runners;
using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Tests;

/// <summary>The deployment runner's settings: off by default, only the key's hash kept, weak or user-shaped keys refused.</summary>
public class DeploymentRunnerOptionsTests
{
    [Fact]
    public void Bind_Enabled_KeepsOnlyTheKeysHashAndTheName()
    {
        var options = Bind(("Enabled", "true"), ("Name", "  Rack GPU  "), ("Key", DeploymentRunnerSupport.Key));

        Assert.True(options.Enabled);
        Assert.Equal("Rack GPU", options.Name);
        Assert.Equal(GpuRunnerTokens.Hash(DeploymentRunnerSupport.Key), options.KeyHash);
        Assert.Null(options.KeyRefused);
    }

    [Fact]
    public void Bind_Nothing_IsOffWithTheDefaultName()
    {
        var options = Bind();

        Assert.False(options.Enabled);
        Assert.Equal(DeploymentRunnerOptions.DefaultName, options.Name);
        Assert.Null(options.KeyHash);
    }

    [Theory]
    [InlineData("short-key")]
    [InlineData("change-me-change-me-change-me-change-me")]
    [InlineData("bwr_0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
    public void Bind_WeakPlaceholderOrUserShapedKey_IsRefused(string key)
    {
        var options = Bind(("Enabled", "true"), ("Key", key));

        Assert.Null(options.KeyHash);
        Assert.NotNull(options.KeyRefused);
        Assert.DoesNotContain(key, options.KeyRefused);
    }

    private static DeploymentRunnerOptions Bind(params (string Key, string Value)[] values) =>
        DeploymentRunnerOptions.Bind(new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>($"Blocwerk:Runners:Deployment:{v.Key}", v.Value)))
            .Build());
}
