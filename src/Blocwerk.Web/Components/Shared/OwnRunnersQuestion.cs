// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>What the switch "only my own runners" asks before it changes.</summary>
/// <param name="On">Whether it is about switching on.</param>
/// <param name="Text">What to know first, or null.</param>
internal sealed record OwnRunnersQuestion(bool On, string? Text);
