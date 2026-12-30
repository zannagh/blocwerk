// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// The labels of one training photo: the owner's draft, or what the model proposed (then with <see cref="Model"/>).
/// Stored as JSON on the project, never as hold rows.
/// </summary>
public sealed record TrainingLabels
{
    public static readonly TrainingLabels Empty = new();

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public List<TrainingHold> Holds { get; init; } = [];

    public List<TrainingArea> Areas { get; init; } = [];

    /// <summary>The owner says every hold on the photo, outside the ignore areas, is labelled.</summary>
    public bool WholeImageChecked { get; init; }

    /// <summary>On a wall's photo until the detector ran: detections people answered "not a hold" on the wall.</summary>
    public List<TrainingHold>? NotHolds { get; init; }

    /// <summary>
    /// On a wall's photo once the detector ran: the proposed holds the wall has not and nobody was asked about. They are
    /// neither labels nor known to be wrong.
    /// </summary>
    public List<Guid>? NotJudged { get; init; }

    /// <summary>Which model produced a proposal; null on a draft.</summary>
    public TrainingModelInfo? Model { get; init; }

    public static TrainingLabels Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Empty;
        }

        return JsonSerializer.Deserialize<TrainingLabels>(json, Json) ?? Empty;
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);
}
