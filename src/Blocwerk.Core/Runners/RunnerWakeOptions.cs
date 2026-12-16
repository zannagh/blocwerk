// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Runners;

/// <summary>
/// Waking the installation's scan computer on demand, from <c>Blocwerk:Runners:Wake:*</c> or <c>RUNNERS__WAKE__*</c>
/// (<c>ENABLED</c>, <c>URL</c>, <c>TOKEN</c>, <c>TIMEOUTSECONDS</c>, <c>RETRIES</c>, <c>BOOTMINUTES</c>, <c>IDLEMINUTES</c>,
/// <c>COOLDOWNMINUTES</c>, <c>KINDS</c>, <c>ALLOWHTTP</c>). Off by default: then nothing is woken or released. The token comes
/// from a secret, never from a values file. The URL must be https unless <c>ALLOWHTTP</c> is true (a hook inside a private
/// network); any other URL is refused and waking stays off.
/// </summary>
public sealed class RunnerWakeOptions
{
    /// <summary>The delays before the second and later tries of a call (the first goes at once).</summary>
    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)];

    /// <summary>Whether the server wakes and releases its scan computer.</summary>
    public bool Enabled { get; init; }

    /// <summary>The hook the wake and release calls are posted to.</summary>
    public Uri? Url { get; init; }

    /// <summary>The bearer token of the hook.</summary>
    public string? Token { get; init; }

    /// <summary>How long one call may take.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Tries of one call, on a network error or a 5xx (a 4xx is not tried again).</summary>
    public int Retries { get; init; } = 3;

    /// <summary>How long after an accepted wake a runner must call; else the wake failed.</summary>
    public TimeSpan BootTime { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>How long the woken runner has nothing to do before it is released.</summary>
    public TimeSpan IdleTime { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>How long no new wake is made after a failed one.</summary>
    public TimeSpan Cooldown { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>The job kinds that wake (wire names, as <see cref="RunnerCapabilities.KindName"/>).</summary>
    public IReadOnlyList<string> Kinds { get; init; } = [RunnerCapabilities.ProcessScan];

    /// <summary>Whether a plain http hook is allowed (the token then travels unencrypted).</summary>
    public bool AllowHttp { get; init; }

    /// <summary>Why the configured URL is refused while waking is enabled, or null.</summary>
    public string? ConfigurationError => !Enabled ? null
        : Url is null ? "RUNNERS__WAKE__URL is missing or not an absolute http(s) URL"
        : Url.Scheme == Uri.UriSchemeHttp && !AllowHttp ? "RUNNERS__WAKE__URL is plain http; use https or set RUNNERS__WAKE__ALLOWHTTP=true"
        : null;

    /// <summary>Whether waking is on and has a usable hook to call.</summary>
    public bool Active => Enabled && Url is not null && ConfigurationError is null;

    /// <summary>The delay before try <paramref name="next"/> (1-based; the first goes at once).</summary>
    public static TimeSpan DelayBefore(int next) =>
        next <= 1 ? TimeSpan.Zero : RetryDelays[Math.Min(next - 2, RetryDelays.Length - 1)];

    /// <summary>Whether a queued job of <paramref name="kind"/> wakes the scan computer.</summary>
    public bool Wakes(Entities.GpuJobKind kind) => Active && Kinds.Contains(RunnerCapabilities.KindName(kind));

    /// <summary>Reads the options from <paramref name="configuration"/>, else from the <c>RUNNERS__WAKE__*</c> environment; out-of-range values keep the defaults.</summary>
    /// <param name="configuration">The app configuration, or null.</param>
    /// <returns>The options.</returns>
    public static RunnerWakeOptions Bind(IConfiguration? configuration)
    {
        var d = new RunnerWakeOptions();
        var kinds = Read(configuration, "Kinds")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new RunnerWakeOptions
        {
            Enabled = bool.TryParse(Read(configuration, "Enabled"), out var enabled) && enabled,
            AllowHttp = bool.TryParse(Read(configuration, "AllowHttp"), out var allowHttp) && allowHttp,
            Url = Uri.TryCreate(Read(configuration, "Url"), UriKind.Absolute, out var url) && url.Scheme is "http" or "https" ? url : null,
            Token = Read(configuration, "Token") is { Length: > 0 } token ? token : null,
            Timeout = Int(configuration, "TimeoutSeconds", 1, 300) is { } secs ? TimeSpan.FromSeconds(secs) : d.Timeout,
            Retries = Int(configuration, "Retries", 1, 10) ?? d.Retries,
            BootTime = Minutes(configuration, "BootMinutes") ?? d.BootTime,
            IdleTime = Minutes(configuration, "IdleMinutes") ?? d.IdleTime,
            Cooldown = Minutes(configuration, "CooldownMinutes") ?? d.Cooldown,
            Kinds = kinds is { Length: > 0 } ? kinds : d.Kinds,
        };
    }

    private static TimeSpan? Minutes(IConfiguration? configuration, string key) =>
        Int(configuration, key, 1, 24 * 60) is { } min ? TimeSpan.FromMinutes(min) : null;

    private static int? Int(IConfiguration? configuration, string key, int min, int max) =>
        int.TryParse(Read(configuration, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && v >= min && v <= max
            ? v
            : null;

    private static string? Read(IConfiguration? configuration, string key) =>
        configuration?[$"Blocwerk:Runners:Wake:{key}"] ?? Environment.GetEnvironmentVariable($"RUNNERS__WAKE__{key.ToUpperInvariant()}");
}
