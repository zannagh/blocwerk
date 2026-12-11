// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>The reporter filed <see cref="ContentReportService.DailyLimit"/> reports in the last 24 hours.</summary>
public sealed class ContentReportLimitException : Exception
{
    /// <summary>The refusal, as shown to the person.</summary>
    public const string Refusal = "You've sent a lot of reports today. Please try again tomorrow, or write to us.";

    public ContentReportLimitException()
        : base(Refusal)
    {
    }
}
