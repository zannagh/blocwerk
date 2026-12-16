// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Recognition;
using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Runners;

/// <summary>
/// The deployment's own 3D runner (<see cref="Entities.RunnerScope.Deployment"/>), from <c>Blocwerk:Runners:Deployment:*</c> or
/// <c>RUNNERS__DEPLOYMENT__ENABLED</c>, <c>RUNNERS__DEPLOYMENT__NAME</c> and <c>RUNNERS__DEPLOYMENT__KEY</c>. The key is hashed
/// as it is read and kept nowhere; it follows <see cref="InstanceKeyPolicy"/> and must not look like a user's <c>bwr_</c> key.
/// </summary>
public sealed class DeploymentRunnerOptions
{
    /// <summary>The runner's name when none is configured.</summary>
    public const string DefaultName = "Deployment 3D runner";

    /// <summary>Whether the deployment runner is on (<c>RUNNERS__DEPLOYMENT__ENABLED</c>, default off).</summary>
    public bool Enabled { get; init; }

    /// <summary>The runner's name (<c>RUNNERS__DEPLOYMENT__NAME</c>), at most 100 characters.</summary>
    public string Name { get; init; } = DefaultName;

    /// <summary>Hex SHA-256 of <c>RUNNERS__DEPLOYMENT__KEY</c>; null without a key or with a refused one.</summary>
    public string? KeyHash { get; init; }

    /// <summary>Why a configured <c>RUNNERS__DEPLOYMENT__KEY</c> was refused (never the key itself), or null.</summary>
    public string? KeyRefused { get; init; }

    public static DeploymentRunnerOptions Bind(IConfiguration? configuration)
    {
        var key = Read(configuration, "Key");
        var refused = string.IsNullOrEmpty(key) ? null : Refusal(key);
        return new DeploymentRunnerOptions
        {
            Enabled = bool.TryParse(Read(configuration, "Enabled"), out var enabled) && enabled,
            Name = GpuJobQueue.Clip(Read(configuration, "Name"), 100) ?? DefaultName,
            KeyHash = !string.IsNullOrEmpty(key) && refused is null ? GpuRunnerTokens.Hash(key) : null,
            KeyRefused = refused,
        };
    }

    /// <summary>Why <paramref name="key"/> cannot be the deployment runner's key, or null when it can.</summary>
    public static string? Refusal(string key) =>
        GpuRunnerTokens.LooksLikeRunnerKey(key) ? "it is shaped like a user's runner key (bwr_…)" : InstanceKeyPolicy.Refusal(key);

    private static string? Read(IConfiguration? configuration, string key) =>
        configuration?[$"Blocwerk:Runners:Deployment:{key}"]
        ?? Environment.GetEnvironmentVariable($"RUNNERS__DEPLOYMENT__{key.ToUpperInvariant()}");
}
