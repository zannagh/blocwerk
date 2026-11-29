// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Visits;

/// <summary>A made 3D view link: its id, the token for the URL, and the last moment it can be used.</summary>
public sealed record View3DSessionLink(Guid LinkId, string Token, DateTimeOffset RedeemBy);
