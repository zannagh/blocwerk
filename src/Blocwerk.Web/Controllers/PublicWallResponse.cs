// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The wall's "public" setting as the caller sees it.</summary>
/// <param name="Available">True when the caller may change the setting: they own the wall and it is not the demo.</param>
/// <param name="IsPublic">Whether the wall is marked public, so that anyone may read it without an account while <paramref name="SwitchedOn"/> is true; false when the setting is not available.</param>
/// <param name="SwitchedOn">
/// False while the server has public walls switched off: nobody reads the wall without an account then, and the owner of a
/// wall still marked public can only make it private.
/// </param>
/// <param name="LeaderboardShown">Whether visitors of the public wall see its leaderboard.</param>
public sealed record PublicWallResponse(bool Available, bool IsPublic, bool SwitchedOn = true, bool LeaderboardShown = false);
