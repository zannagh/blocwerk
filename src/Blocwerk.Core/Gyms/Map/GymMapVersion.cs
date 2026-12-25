// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>One published version, without its content.</summary>
public sealed record GymMapVersion(int Number, DateTimeOffset PublishedAt, string? By, string Summary, bool Current);
