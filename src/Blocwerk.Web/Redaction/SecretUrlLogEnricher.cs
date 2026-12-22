// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Serilog.Core;
using Serilog.Events;

namespace Blocwerk.Web.Redaction;

/// <summary>
/// Hides the secret parts of addresses (<see cref="SecretUrlParts"/>) in every value of every log line: the framework's
/// request lines, the request path it attaches to each line of a request, and our own. Added last, so it sees all of them.
/// Text that is not a value (an exception's message) stays as it is.
/// </summary>
public sealed class SecretUrlLogEnricher : ILogEventEnricher
{
    /// <inheritdoc/>
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        List<LogEventProperty>? changed = null;
        foreach (var (name, value) in logEvent.Properties)
        {
            var clean = Clean(value);
            if (!ReferenceEquals(clean, value))
            {
                (changed ??= []).Add(new LogEventProperty(name, clean));
            }
        }

        foreach (var property in changed ?? [])
        {
            logEvent.AddOrUpdateProperty(property);
        }
    }

    private static LogEventPropertyValue Clean(LogEventPropertyValue value)
    {
        switch (value)
        {
            case ScalarValue { Value: string text }:
                var clean = SecretUrlParts.Redact(text);
                return ReferenceEquals(clean, text) ? value : new ScalarValue(clean);
            case SequenceValue sequence:
                var elements = sequence.Elements.Select(Clean).ToList();
                return elements.Where((e, i) => !ReferenceEquals(e, sequence.Elements[i])).Any() ? new SequenceValue(elements) : value;
            case StructureValue structure:
                var properties = structure.Properties.Select(p => new LogEventProperty(p.Name, Clean(p.Value))).ToList();
                return properties.Where((p, i) => !ReferenceEquals(p.Value, structure.Properties[i].Value)).Any()
                    ? new StructureValue(properties, structure.TypeTag)
                    : value;
            case DictionaryValue dictionary:
                var entries = dictionary.Elements.Select(e => KeyValuePair.Create(e.Key, Clean(e.Value))).ToList();
                return entries.Any(e => !ReferenceEquals(e.Value, dictionary.Elements[e.Key])) ? new DictionaryValue(entries) : value;
            default:
                return value;
        }
    }
}
