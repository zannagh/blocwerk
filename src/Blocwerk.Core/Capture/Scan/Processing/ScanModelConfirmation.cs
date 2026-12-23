// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// What a person decided on a scan's proposed 3D model; nothing else of it can be changed here: a body with any other member
/// (a misspelled <c>angleDeg</c>, say) is refused with 400 instead of confirming with the measured angle.
/// </summary>
/// <param name="AngleDeg">The main surface's angle from vertical, 0 to 90; null keeps the measured one (rounded).</param>
/// <param name="KeepUnsure">The ids of the unsure pieces that are part of the wall; any other unsure piece is dropped.</param>
/// <param name="ModelId">The proposed model the person looked at; another one waiting by now is a 409. Null does not check.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ScanModelConfirmation(int? AngleDeg, IReadOnlyList<string>? KeepUnsure, Guid? ModelId = null);
