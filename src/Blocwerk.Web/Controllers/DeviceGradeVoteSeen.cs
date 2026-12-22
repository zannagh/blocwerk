// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>One grade's votes as a screen showed them.</summary>
/// <param name="Grade">The Font grade.</param>
/// <param name="Count">How many people gave it.</param>
public sealed record DeviceGradeVoteSeen(string Grade, int Count);
