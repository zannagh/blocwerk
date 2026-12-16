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

    [Theory]
    [InlineData("true", true)]
    [InlineData("1", true)]
    [InlineData("YES", true)]
    [InlineData(" on ", true)]
    [InlineData("False", false)]
    [InlineData("0", false)]
    [InlineData("no", false)]
    [InlineData("off", false)]
    public void Bind_Enabled_AcceptsTheUsualYesAndNoWords(string value, bool expected)
    {
        var options = Bind(("Enabled", value));

        Assert.Equal(expected, options.Enabled);
        Assert.Null(options.EnabledUnrecognized);
    }

    [Fact]
    public void Bind_Enabled_SomethingElse_StaysOffAndIsReported()
    {
        var options = Bind(("Enabled", "enabled"));

        Assert.False(options.Enabled);
        Assert.Equal("enabled", options.EnabledUnrecognized);
    }

    [Fact]
    public void Bind_BlankConfigValue_FallsThroughToTheEnvironmentVariable()
    {
        const string variable = "RUNNERS__DEPLOYMENT__NAME";
        var before = Environment.GetEnvironmentVariable(variable);
        Environment.SetEnvironmentVariable(variable, "From the environment");
        try
        {
            Assert.Equal("From the environment", Bind(("Name", "  ")).Name);
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, before);
        }
    }

    private static DeploymentRunnerOptions Bind(params (string Key, string Value)[] values) =>
        DeploymentRunnerOptions.Bind(new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>($"Blocwerk:Runners:Deployment:{v.Key}", v.Value)))
            .Build());
}
