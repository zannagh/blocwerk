// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Configuration;

/// <summary>Wall Training limits (<c>Blocwerk:Training:*</c>, env <c>TRAINING__*</c>).</summary>
public class TrainingSettings
{
    public const string TotalQuotaVariable = "TRAINING__TOTALQUOTABYTES";

    /// <summary>The default of <see cref="TotalQuotaBytes"/>: 20 GB.</summary>
    public const long DefaultTotalQuotaBytes = 20L * 1024 * 1024 * 1024;

    /// <summary>
    /// What <c>TRAINING__OPENTOEVERYBODY</c> says; null when not set. It only counts until an administrator chose a level
    /// on the Wall Training page (<see cref="Entities.TrainingInstanceSetting"/>).
    /// </summary>
    public bool? OpenToEverybody { get; set; }

    /// <summary>The level before an administrator chose one: named people when set to false, everybody otherwise.</summary>
    public TrainingAccessLevel DefaultAccess => OpenToEverybody == false ? TrainingAccessLevel.Named : TrainingAccessLevel.Everybody;

    /// <summary>Stored bytes one user may hold, all projects together.</summary>
    public long QuotaBytes { get; set; } = 2L * 1024 * 1024 * 1024;

    /// <summary>Stored bytes of all users together, from which on no new photo is taken. 0: no limit.</summary>
    public long TotalQuotaBytes { get; set; } = DefaultTotalQuotaBytes;

    public int MaxProjectsPerUser { get; set; } = 100;

    /// <summary>Photos a visitor without an account may hold.</summary>
    public int MaxProjectsPerGuest { get; set; } = 5;

    /// <summary>The most bytes a visitor without an account may hold; <see cref="QuotaBytes"/> when that is less.</summary>
    public const long GuestQuotaBytes = 500L * 1024 * 1024;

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
    /// <c>TRAINING__OPENTOEVERYBODY</c> as configured. Empty is null; anything that is not "true" is false, so a typo
    /// never opens the instance.
    /// </summary>
    public static bool? ParseOpenToEverybody(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : bool.TryParse(value.Trim(), out var open) && open;

    /// <summary>
    /// <see cref="TotalQuotaBytes"/> as configured; empty is the default. Anything but a number of bytes stops the start: read as "no
    /// limit" it would leave the volume open without a word.
    /// </summary>
    public static long ParseTotalQuota(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return DefaultTotalQuotaBytes;
        }

        return long.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var bytes)
            ? bytes
            : throw new InvalidOperationException(
                $"{TotalQuotaVariable}: '{value}' is not a number of bytes. Write 5368709120 for 5 GB, for example, or 0 for no limit.");
    }
}
