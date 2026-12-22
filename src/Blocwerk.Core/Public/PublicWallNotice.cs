// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>What the notice about visitors of a public wall says to one member.</summary>
/// <param name="Walls">The names of their public walls, in name order.</param>
/// <param name="Shares">Whether they share their info, so that visitors read their own name.</param>
/// <param name="AsOf">When this was read: closing the notice stores this moment, so a wall made public since is not missed.</param>
public sealed record PublicWallNotice(IReadOnlyList<string> Walls, bool Shares, DateTimeOffset AsOf);
