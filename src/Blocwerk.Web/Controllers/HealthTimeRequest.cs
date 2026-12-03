// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Web.Controllers;

/// <summary>Body of <c>PUT /api/v1/me/activities/{id}/time</c>: a workout's times, matched on the phone.</summary>
public sealed class HealthTimeRequest
{
    /// <summary>The activity's revision the workout was matched against.</summary>
    [JsonRequired]
    public int Revision { get; set; }

    [JsonRequired]
    [JsonConverter(typeof(OffsetDateTimeConverter))]
    public DateTimeOffset Start { get; set; }

    [JsonRequired]
    [JsonConverter(typeof(OffsetDateTimeConverter))]
    public DateTimeOffset End { get; set; }

    /// <summary>The workout's effort rating in Health, 1 to 10; absent when it has none. A rating given in Blocwerk stays.</summary>
    public int? Effort { get; set; }
}
