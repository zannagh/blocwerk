// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Visits;

/// <summary>A used 3D view link: the visit grant for the cookie and the boulder the view opens on.</summary>
public sealed record View3DRedemption(VisitGrant Grant, Guid? BoulderId);
