// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Levels;

/// <summary>So many boulders change from one grade to another.</summary>
public sealed record GradeLevelChange(string From, string To, int Boulders);
