// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The notice about visitors of a public wall, as the app shows it.</summary>
/// <param name="Walls">The names of the public walls it is about.</param>
/// <param name="SharesInfo">Whether visitors see this person as themselves, with all of their comments.</param>
/// <param name="LeftOut">Whether they answered "nothing", or shared before and stopped: visitors see none of their comments and nothing they did.</param>
/// <param name="CommentsSince">From when on visitors read their comments; null while that begins when they mark the notice as seen.</param>
/// <param name="AsOf">To be sent back when it is marked as seen.</param>
public sealed record PublicWallNoticeResponse(IReadOnlyList<string> Walls, bool SharesInfo, bool LeftOut, DateTimeOffset? CommentsSince, DateTimeOffset AsOf);
