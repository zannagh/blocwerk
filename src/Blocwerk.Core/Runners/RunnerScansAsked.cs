// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Core.Runners;

/// <summary><c>POST /api/runners/scans/waiting</c>: the scans a runner still has files of (at most <see cref="Most"/>).</summary>
/// <param name="ScanIds">The scans, by the id their work folders have.</param>
public sealed record RunnerScansAsked([property: JsonPropertyName("scanIds")] IReadOnlyList<Guid>? ScanIds)
{
    /// <summary>The most scans in one question.</summary>
    public const int Most = 100;
}
