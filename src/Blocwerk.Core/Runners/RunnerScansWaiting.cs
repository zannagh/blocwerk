// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Core.Runners;

/// <summary>The answer to <see cref="RunnerScansAsked"/>: a runner keeps the files of these and may remove the others'.</summary>
/// <param name="Waiting">Those of the asked scans that a job is waiting or running for.</param>
public sealed record RunnerScansWaiting([property: JsonPropertyName("waiting")] IReadOnlyList<Guid> Waiting);
