// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;

namespace Blocwerk.Core.Assets.Resolution;

/// <summary>
/// The bytes of a photo as the public audience gets them: with every piece of metadata removed (a photo stored before
/// uploads were cleaned can still carry where it was taken), no colour profile and no embedded thumbnail, keeping only
/// the orientation (<see cref="StoredPhotoSanitizer.SanitizeForPublic"/>). A photo whose format cannot be cleaned, or
/// that does not pass the inspection of its cleaned copy, is refused: a visitor gets no photo sooner than one with a location in it. Cleaned copies are kept in memory by key,
/// least recently used first out, up to <see cref="MaxBytes"/> in all.
/// </summary>
public static class PublicPhotoCleaner
{
    /// <summary>The most bytes of cleaned photos kept; a single photo above it is cleaned on every request and not kept.</summary>
    public const long MaxBytes = 64L * 1024 * 1024;

    private static readonly CleanedPhotoStore Kept = new(MaxBytes);

    /// <summary>The kept cleaned copy for <paramref name="key"/>, or null: ask before loading the stored photo.</summary>
    /// <param name="key">The stored photo's hash (lowercase hex), with the width appended for a rendition.</param>
    /// <returns>The cleaned bytes, or null when none is kept.</returns>
    public static byte[]? Find(string key) => Kept.Find(key);

    /// <summary>
    /// The kept bytes for <paramref name="key"/>, or what <paramref name="make"/> produces, which is then kept. For images
    /// the server makes itself for visitors (a blurred avatar): new pixels, so there is nothing to clean.
    /// </summary>
    /// <param name="key">The key the bytes are kept under.</param>
    /// <param name="make">Makes the bytes on a miss; null is not kept.</param>
    /// <returns>The bytes, or null.</returns>
    public static byte[]? GetOrMake(string key, Func<byte[]?> make)
    {
        if (Find(key) is { } kept)
        {
            return kept;
        }

        var made = make();
        if (made is not null)
        {
            Kept.Keep(key, made);
        }

        return made;
    }

    /// <summary>The photo without metadata, or null when that cannot be guaranteed. Cleans once and keeps the result.</summary>
    /// <param name="key">The key the cleaned copy is kept under (<see cref="Find"/>).</param>
    /// <param name="stored">The stored bytes.</param>
    /// <returns>The cleaned bytes, or null to refuse.</returns>
    public static byte[]? Clean(string key, byte[] stored)
    {
        if (Find(key) is { } kept)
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
            cleaned = StoredPhotoSanitizer.SanitizeForPublic(stored);
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        // Fail closed: what is about to be served is inspected again, once per photo (the result is kept).
        if (!StoredPhotoSanitizer.IsCleanForPublic(cleaned))
        {
            return null;
        }

        Kept.Keep(key, cleaned);
        return cleaned;
    }
}
