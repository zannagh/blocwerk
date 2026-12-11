// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Demo;

/// <summary>
/// The accounts a demo wall copy makes: its owner and the made-up climbers that stand in for the source wall's people.
/// They are nobody: no identity, no e-mail, no password, no avatar, and an identifier no login can produce, so no
/// sign-in resolves onto them.
/// </summary>
public static class DemoUsers
{
    /// <summary>The identifier prefix of every demo account; a login never makes an identifier like it.</summary>
    public const string IdentifierPrefix = "system:demo:";

    /// <summary>The demo wall owner's name.</summary>
    public const string OwnerName = "Blocwerk demo";

    /// <summary>True when <paramref name="identifier"/> is a demo account's.</summary>
    /// <param name="identifier">A user's identifier.</param>
    /// <returns>Whether no session may act as that user.</returns>
    public static bool IsDemoIdentifier(string? identifier) =>
        identifier?.StartsWith(IdentifierPrefix, StringComparison.Ordinal) == true;

    /// <summary>A new demo account with <paramref name="name"/> and nothing else.</summary>
    /// <param name="name">The shown name.</param>
    /// <returns>The unsaved user.</returns>
    public static User Create(string name)
    {
        var id = Guid.NewGuid();
        return new User { Id = id, Identifier = $"{IdentifierPrefix}{id:N}", DisplayName = name };
    }
}
