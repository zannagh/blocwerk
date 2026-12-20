// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>One of a gym's walls in the gym's list.</summary>
/// <param name="Id">The wall.</param>
/// <param name="Name">Its name.</param>
/// <param name="PhotoSha256">The cover photo's hash for the asset route, or null without a photo.</param>
public sealed record GymWallView(Guid Id, string Name, string? PhotoSha256);
