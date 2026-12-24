// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services;

/// <summary>
/// A hold was to be added or updated with a name longer than <see cref="Hold.MaxNameLength"/>. Nothing of that hold was
/// written. A type of its own, so that a batch can leave out this one hold and save the rest.
/// </summary>
public sealed class HoldNameTooLongException() : UserFacingException(Refusal)
{
    /// <summary>The sentence for the user.</summary>
    public const string Refusal = "A hold's name can have at most 64 characters.";

    /// <summary>Throws when <paramref name="name"/> does not fit.</summary>
    /// <param name="name">The name to be stored, or null.</param>
    public static void ThrowIfTooLong(string? name)
    {
        if (name?.Length > Hold.MaxNameLength)
        {
            throw new HoldNameTooLongException();
        }
    }
}
