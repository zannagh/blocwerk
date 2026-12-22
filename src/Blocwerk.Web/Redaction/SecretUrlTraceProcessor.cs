// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Diagnostics;
using OpenTelemetry;

namespace Blocwerk.Web.Redaction;

/// <summary>
/// Hides the secret parts of addresses (<see cref="SecretUrlParts"/>) in every tag of a finished trace span. Registered
/// before the exporter, so nothing leaves the process before it ran.
/// </summary>
public sealed class SecretUrlTraceProcessor : BaseProcessor<Activity>
{
    /// <inheritdoc/>
    public override void OnEnd(Activity data)
    {
        foreach (var (key, value) in data.TagObjects.ToList())
        {
            // A tag may hold the path itself, which the exporter writes as text.
            if (value is string or PathString && value.ToString() is { } text && SecretUrlParts.Redact(text) is var clean && !ReferenceEquals(clean, text))
            {
                data.SetTag(key, clean);
            }
        }
    }
}
