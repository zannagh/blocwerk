// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Roadmap;

/// <summary>Text from GitHub as the page takes it: one line, of a sane length.</summary>
internal static class RoadmapText
{
    /// <summary>The text on one line and cut after <paramref name="max"/> characters, or null when nothing is left.</summary>
    /// <param name="text">Anything.</param>
    /// <param name="max">The longest answer, the dots included.</param>
    /// <returns>Plain text, not encoded: whoever shows it encodes it.</returns>
    public static string? Line(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (line.Length <= max)
        {
            return line;
        }

        // Never between the halves of a character outside the basic plane.
        var cut = char.IsHighSurrogate(line[max - 2]) ? max - 2 : max - 1;
        return line[..cut].TrimEnd() + "…";
    }
}
