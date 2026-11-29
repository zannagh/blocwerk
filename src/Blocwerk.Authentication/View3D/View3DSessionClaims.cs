// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Authentication.View3D;

/// <summary>What a 3D view token binds: its link, the member it was made for, the wall, the boulder and its deadline.</summary>
public sealed record View3DSessionClaims(Guid LinkId, Guid UserId, Guid WallId, Guid? BoulderId, DateTimeOffset RedeemBy);
