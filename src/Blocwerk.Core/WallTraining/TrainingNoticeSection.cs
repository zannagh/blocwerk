// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>One part of <see cref="TrainingNotice"/>.</summary>
/// <param name="Heading">What it is about.</param>
/// <param name="Text">The text.</param>
public sealed record TrainingNoticeSection(string Heading, string Text);
