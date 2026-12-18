// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>
/// The picture a visitor gets of someone who does not share their info, decided in this one place: a blur of their own
/// picture that varies with the visit (<see cref="BlurredAvatar"/>). The variation is a keyed hash under the visit's
/// server-side secret, bound to the wall and the person, so a visitor can neither predict it nor ask for the same image
/// on another visit or wall.
/// </summary>
public static class HiddenAvatar
{
    /// <summary>The content type of <see cref="For"/>.</summary>
    public const string ContentType = "image/jpeg";

    /// <summary>The picture to serve for a person who does not share their info, or null when theirs cannot be read.</summary>
    /// <param name="original">The person's own picture.</param>
    /// <param name="key">The visit.</param>
    /// <param name="userId">The person.</param>
    /// <returns>This visit's blurred image of the picture.</returns>
    public static byte[]? For(byte[] original, VisitKey key, Guid userId) => BlurredAvatar.Make(original, key.Hash("blur", userId));
}
