// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Grades;

/// <summary>One of a gym's own grades, by name.</summary>
/// <param name="Id">The level.</param>
/// <param name="Name">What the gym calls it.</param>
public sealed record GradeLevelName(Guid Id, string Name);
