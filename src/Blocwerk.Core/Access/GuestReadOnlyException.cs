// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Access;

/// <summary>A wall write refused because the acting user is a <see cref="Enums.WallRole.Guest"/> of that wall.</summary>
public sealed class GuestReadOnlyException : UnauthorizedAccessException
{
    /// <summary>The refusal as the web and the API show it.</summary>
    public const string Refusal = "You're a guest on this wall: you can look around, but not change anything.";

    public GuestReadOnlyException()
        : base(Refusal)
    {
    }
}
