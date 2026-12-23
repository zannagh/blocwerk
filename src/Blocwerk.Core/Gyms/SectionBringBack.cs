// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>What came of bringing several boulders back at once.</summary>
/// <param name="BroughtBack">How many stand there again.</param>
/// <param name="Left">How many stay in the archive, because their section is full.</param>
public sealed record SectionBringBack(int BroughtBack, int Left);
