// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;

namespace Blocwerk.Core.Capture.Corrections;

/// <summary>A piece the scan was not sure of and the model does not have: its place in the list and its stored surface.</summary>
internal sealed record ScanPiece(int Number, string Id, string Reason, double AreaM2, JsonObject Facet);
