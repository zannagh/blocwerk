// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture;

/// <summary>
/// Legacy prefix retained for reading historical timeline changes.
/// </summary>
internal static class CaptureResolveMark
{
    public const string Mark = "resolve:";

    public static bool IsResolving(string? solveJobId) => solveJobId?.StartsWith(Mark, StringComparison.Ordinal) == true;
}
