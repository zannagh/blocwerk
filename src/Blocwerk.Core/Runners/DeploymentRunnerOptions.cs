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

    /// <summary>
    /// A <c>RUNNERS__DEPLOYMENT__ENABLED</c> value that is not a yes or a no (the runner stays off), or null. Never the key.
    /// </summary>
    public string? EnabledUnrecognized { get; init; }

    /// <summary>
    /// Reads the settings from <paramref name="configuration"/> (<c>Blocwerk:Runners:Deployment:*</c>), each falling back to its
    /// environment variable when missing or blank. Hashes the key at once and keeps only the hash, or the reason it is refused.
    /// </summary>
    public static DeploymentRunnerOptions Bind(IConfiguration? configuration)
    {
        var key = Read(configuration, "Key");
        var refused = string.IsNullOrEmpty(key) ? null : Refusal(key);
        var enabled = ParseFlag(Read(configuration, "Enabled"));
        return new DeploymentRunnerOptions
        {
            Enabled = enabled == true,
            EnabledUnrecognized = enabled is null ? Read(configuration, "Enabled") : null,
            Name = GpuJobQueue.Clip(Read(configuration, "Name"), 100) ?? DefaultName,
            KeyHash = !string.IsNullOrEmpty(key) && refused is null ? GpuRunnerTokens.Hash(key) : null,
            KeyRefused = refused,
        };
    }

    /// <summary>Why <paramref name="key"/> cannot be the deployment runner's key, or null when it can.</summary>
    public static string? Refusal(string key) =>
        GpuRunnerTokens.LooksLikeRunnerKey(key) ? "it is shaped like a user's runner key (bwr_…)" : InstanceKeyPolicy.Refusal(key);

    /// <summary>
    /// <c>true</c>/<c>1</c>/<c>yes</c>/<c>on</c> or <c>false</c>/<c>0</c>/<c>no</c>/<c>off</c> (any case); false when unset,
    /// null for anything else.
    /// </summary>
    public static bool? ParseFlag(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" or "false" or "0" or "no" or "off" => false,
        "true" or "1" or "yes" or "on" => true,
        _ => null,
    };

    private static string? Read(IConfiguration? configuration, string key) =>
        configuration?[$"Blocwerk:Runners:Deployment:{key}"] is { } value && !string.IsNullOrWhiteSpace(value)
            ? value
            : Environment.GetEnvironmentVariable($"RUNNERS__DEPLOYMENT__{key.ToUpperInvariant()}");
}
