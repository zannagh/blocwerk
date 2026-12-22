// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>What the notice about visitors of a public wall says to one member.</summary>
/// <param name="Walls">The names of the public walls it is about, in name order.</param>
/// <param name="Shares">Whether they share their info, so that visitors read their own name and all of their comments.</param>
/// <param name="LeftOut">Whether they shared before and stopped: visitors then see none of their comments and nothing they did.</param>
/// <param name="CommentsSince">
/// From when on visitors read the comments of somebody who does not share; null while this is the first notice: then it
/// begins when they close it.
/// </param>
/// <param name="AsOf">When this was read: closing the notice stores this moment, so a wall made public since is not missed.</param>
public sealed record PublicWallNotice(IReadOnlyList<string> Walls, bool Shares, bool LeftOut, DateTimeOffset? CommentsSince, DateTimeOffset AsOf);
