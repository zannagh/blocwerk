// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Capture.Retention;

/// <summary>
/// How long received iPhone scans are kept (<see cref="ScanRetention"/>). Settings <c>Blocwerk:Scan:…</c> or
/// <c>SCAN__…</c>.
/// </summary>
public sealed class ScanRetentionOptions
{
    /// <summary>Raw files go this long after the scan's update was applied or discarded. <c>RawRetentionDays</c> (0 = keep); default 30.</summary>
    public TimeSpan? RawAfterUpdate { get; init; } = TimeSpan.FromDays(30);

    /// <summary>A scan nobody processed goes this long after it arrived or last failed. <c>UnprocessedRetentionDays</c> (0 = keep); default 14.</summary>
    public TimeSpan? Unprocessed { get; init; } = TimeSpan.FromDays(14);

    /// <summary>The wall's admins are warned at least this long before an unprocessed scan goes. <c>RetentionWarningDays</c> (1–60); default 3.</summary>
    public TimeSpan WarningLead { get; init; } = TimeSpan.FromDays(3);

    /// <summary>
    /// Only report what would go: no warnings, no deleting. <c>RetentionDryRun</c> (<c>false</c> turns deleting on);
    /// default true. Separate from the capture retention's switch, so turning that on never starts this one unseen.
    /// </summary>
    public bool DryRun { get; init; } = true;

    /// <summary>The defaults, with each setting read from configuration when set.</summary>
    public static ScanRetentionOptions Bind(IConfiguration? configuration)
    {
        var defaults = new ScanRetentionOptions();
        return new ScanRetentionOptions
        {
            RawAfterUpdate = Days(configuration, "RawRetentionDays", defaults.RawAfterUpdate),
            Unprocessed = Days(configuration, "UnprocessedRetentionDays", defaults.Unprocessed),
            WarningLead = int.TryParse(Read(configuration, "RetentionWarningDays"), out var lead) && lead is >= 1 and <= 60
                ? TimeSpan.FromDays(lead)
                : defaults.WarningLead,
            DryRun = !bool.TryParse(Read(configuration, "RetentionDryRun"), out var dryRun) || dryRun,
        };
    }

    private static TimeSpan? Days(IConfiguration? configuration, string key, TimeSpan? fallback) =>
        int.TryParse(Read(configuration, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var days) && days is >= 0 and <= 3650
            ? (days == 0 ? null : TimeSpan.FromDays(days))
            : fallback;

    private static string? Read(IConfiguration? configuration, string key) =>
        configuration?[$"Blocwerk:Scan:{key}"] ?? Environment.GetEnvironmentVariable($"SCAN__{key.ToUpperInvariant()}");
}
