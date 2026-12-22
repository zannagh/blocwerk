// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>Somebody who left something on a wall, as the server knows them, before a guest is shown anything.</summary>
/// <param name="Id">The user id; never sent to a guest.</param>
/// <param name="Name">The name members see.</param>
/// <param name="Aliases">Every other name or handle of theirs a comment could use.</param>
/// <param name="Showing">Whether a guest is shown them, and how.</param>
/// <param name="ToldAt">When they first saw the notice that visitors can read their comments; null when never.</param>
public sealed record GuestPerson(Guid Id, string Name, IReadOnlyList<string> Aliases, GuestShowing Showing, DateTimeOffset? ToldAt = null);
