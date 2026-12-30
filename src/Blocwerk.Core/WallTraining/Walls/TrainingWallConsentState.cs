// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Walls;

/// <summary>The wall's switch as its owner sees it.</summary>
/// <param name="On">Whether the owner agreed.</param>
/// <param name="Since">When, while it is on.</param>
/// <param name="TextChanged">On, but with an older text: photos are made again only once the current one is accepted.</param>
/// <param name="CanSwitchOn">Whether the owner may use Wall Training. Switching off is always possible.</param>
/// <param name="Photos">The training photos made from this wall, which switching off takes back.</param>
public sealed record TrainingWallConsentState(bool On, DateTimeOffset? Since, bool TextChanged, bool CanSwitchOn, int Photos);
