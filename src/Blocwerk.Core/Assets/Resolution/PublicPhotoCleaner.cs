// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Blocwerk.Core.Capture;

namespace Blocwerk.Core.Assets.Resolution;

/// <summary>
/// The bytes of a photo as the public audience gets them: with every piece of metadata removed (a photo stored before
/// uploads were cleaned can still carry where it was taken), keeping only the orientation. A photo whose format cannot
/// be cleaned, or that still shows metadata afterwards, is refused: a visitor gets no photo sooner than one with a
/// location in it. The cleaned copy of the last photos served is kept in memory by hash.
/// </summary>
public static class PublicPhotoCleaner
{
    private const int Kept = 64;

    private static readonly ConcurrentDictionary<string, byte[]> Cleaned = new(StringComparer.Ordinal);

    /// <summary>The photo without metadata, or null when that cannot be guaranteed.</summary>
    /// <param name="sha">The stored photo's hash (lowercase hex), the key of the kept copy.</param>
    /// <param name="stored">The stored bytes.</param>
    /// <returns>The cleaned bytes, or null to refuse.</returns>
    public static byte[]? Clean(string sha, byte[] stored)
    {
        if (Cleaned.TryGetValue(sha, out var kept))
        {
            return kept;
        }

        if (!ImageMetadataStripper.CanStrip(stored))
        {
            return null;
        }

        byte[] cleaned;
        try
        {
            cleaned = StoredPhotoSanitizer.Sanitize(stored);
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        var facts = StoredPhotoSanitizer.Inspect(cleaned);
        if (facts.HasLocation || facts.NeedsCleaning)
        {
            return null;
        }

        if (Cleaned.Count >= Kept)
        {
            Cleaned.Clear();
        }

        Cleaned[sha] = cleaned;
        return cleaned;
    }
}
