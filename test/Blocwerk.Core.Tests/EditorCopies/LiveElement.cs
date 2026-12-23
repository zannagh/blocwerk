// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Text.RegularExpressions;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>An element of a rendered page, with the events it listens to.</summary>
internal sealed record LiveElement(string Tag, IReadOnlyDictionary<string, string> Attributes, IReadOnlyDictionary<string, ulong> Events)
{
    /// <summary>The HTML inside it.</summary>
    public string Inner { get; set; } = string.Empty;

    /// <summary>What a person reads on it.</summary>
    public string Text => WebUtility.HtmlDecode(Regex.Replace(Regex.Replace(Inner, "<[^>]*>", " "), "\\s+", " ")).Trim();

    /// <summary>The attribute, or an empty text.</summary>
    public string this[string attribute] => Attributes.GetValueOrDefault(attribute, string.Empty);
}
