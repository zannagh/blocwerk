// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;

namespace Blocwerk.Core.Recognition.Remote;

/// <summary>
/// The photo the recognition calls of the current flow are about, opened by the flows a new wall or a wall update goes
/// through (the first photo, a staged panel, an imported scan's panels). A job queued inside it without a caller key of its
/// own is keyed <c>photo:{key}</c>, which is how the progress API tells that photo work from a hold search, a capture's
/// follow-up or an editor's tap. Jobs that carry a key already keep it: a caller finds them again by it.
/// </summary>
public static class RecognitionPhotoScope
{
    /// <summary>The start of the caller key of a job queued for a photo.</summary>
    public const string Prefix = "photo:";

    internal static readonly AsyncLocal<string?> Ambient = new();

    /// <summary>Gets the caller key a job queued now gets, or null outside any scope.</summary>
    public static string? CallerKey => Ambient.Value is { } key ? Prefix + key : null;

    /// <summary>Opens a scope for the photo named <paramref name="photoKey"/> (at most 190 characters); dispose it when the flow is done.</summary>
    public static IDisposable Begin(string photoKey)
    {
        var previous = Ambient.Value;
        Ambient.Value = photoKey;
        return new RecognitionPhotoScopeHandle(previous);
    }

    /// <summary>Opens a scope for the photo with these bytes (the key is their hash, so one photo is one key through every step).</summary>
    public static IDisposable Begin(byte[] image) => Begin(KeyOf(image));

    /// <summary>The key of the photo with these bytes: a hash, so every step of one photo agrees on it.</summary>
    public static string KeyOf(byte[] image) => Convert.ToHexString(SHA256.HashData(image))[..32];
}
