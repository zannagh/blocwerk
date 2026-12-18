// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>The made-up names visitors read instead of a person's (the embedded <c>pseudonyms.txt</c>, several hundred).</summary>
public static class PseudonymPool
{
    private const string Resource = "Blocwerk.Core.Public.pseudonyms.txt";

    /// <summary>Gets the names, in the file's order.</summary>
    public static IReadOnlyList<string> Names { get; } = Load();

    private static List<string> Load()
    {
        using var stream = typeof(PseudonymPool).Assembly.GetManifestResourceStream(Resource)
            ?? throw new InvalidOperationException($"{Resource} is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd()
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }
}
