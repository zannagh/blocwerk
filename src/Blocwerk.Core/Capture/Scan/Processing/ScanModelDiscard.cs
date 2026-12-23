// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>Which proposed 3D model a person drops.</summary>
/// <param name="ModelId">The proposed model the person looked at; another one waiting by now is a 409. Null does not check.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ScanModelDiscard(Guid? ModelId = null);
