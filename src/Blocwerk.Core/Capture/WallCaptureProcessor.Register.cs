// <copyright file="WallCaptureProcessor.Register.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using System.Text.Json;
using Blocwerk.Core.Geometry;

namespace Blocwerk.Core.Capture;

/// <summary>What the registration stage decided about a solved model.</summary>
/// <param name="Json">The document to import: in the active model's frame when registered, else as solved.</param>
/// <param name="Activate">False when it could not be tied to the active model: stored, but not activated.</param>
/// <param name="Refusal">Why it was not activated (admin-safe), when refused.</param>
internal sealed record FrameOutcome(string Json, bool Activate, string? Refusal);

public sealed partial class WallCaptureProcessor
{
    private static WallGeometryDocument? TryParse(string json)
    {
        try
        {
            return WallGeometryDocument.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
