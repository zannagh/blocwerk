// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;

namespace Blocwerk.Core.Configuration;

/// <summary>Wall Training limits (<c>Blocwerk:Training:*</c>, env <c>TRAINING__*</c>).</summary>
public class TrainingSettings
{
    public const string TotalQuotaVariable = "TRAINING__TOTALQUOTABYTES";

    /// <summary>
    /// Wall Training is on for every account but those an administrator switched off, not only for those switched on. Off
    /// unless set; each photo still needs an administrator's approval.
    /// </summary>
    public bool OpenToEverybody { get; set; }

    /// <summary>Stored bytes one user may hold, all projects together.</summary>
    public long QuotaBytes { get; set; } = 2L * 1024 * 1024 * 1024;

    /// <summary>Stored bytes of all users together, from which on no new photo is taken. 0 (the default): no limit.</summary>
    public long TotalQuotaBytes { get; set; }

    public int MaxProjectsPerUser { get; set; } = 100;

    public long MaxUploadBytes { get; set; } = 40L * 1024 * 1024;

    /// <summary>The shortest side a photo may have, in pixels.</summary>
    public int MinShortSide { get; set; } = 800;

    /// <summary>
    /// Photos decoded at the same time, across all users. Each takes up to a few hundred megabytes while it is turned
    /// into what is stored. One user always has at most one upload in progress.
    /// </summary>
    public int ParallelIntakes { get; set; } = 2;

    /// <summary>Photos measured blurrier than this are left out of a training download (and named in its report).</summary>
    public double ExportMinSharpness { get; set; } = 20;

    /// <summary>
    /// <see cref="TotalQuotaBytes"/> as configured; empty is 0. Anything but a number of bytes stops the start: read as "no
    /// limit" it would leave the volume open without a word.
    /// </summary>
    public static long ParseTotalQuota(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return 0;
        }

        return long.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var bytes)
            ? bytes
            : throw new InvalidOperationException(
                $"{TotalQuotaVariable}: '{value}' is not a number of bytes. Write 5368709120 for 5 GB, for example, or 0 for no limit.");
    }
}
