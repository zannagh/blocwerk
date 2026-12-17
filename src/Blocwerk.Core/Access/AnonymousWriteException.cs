// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Access;

/// <summary>A save refused because the request is an anonymous one.</summary>
public sealed class AnonymousWriteException : UnauthorizedAccessException
{
    /// <summary>The refusal as the web and the API show it.</summary>
    public const string Refusal = "Sign in to change anything.";

    public AnonymousWriteException()
        : base(Refusal)
    {
    }
}
