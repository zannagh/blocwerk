// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>One part of the notice.</summary>
/// <param name="Heading">What it is about.</param>
/// <param name="Text">The text.</param>
public sealed record DeviceTrainingNoticeSection(string Heading, string Text);
