// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Demo;

/// <summary>What <see cref="DemoHoldCopy"/> copied: the source to demo maps of the live holds and panels.</summary>
/// <param name="Holds">Source hold id to demo hold id.</param>
/// <param name="Panels">Source panel id to the demo panel.</param>
/// <param name="PhotoWithheld">A live panel's photo was left out or replaced on the app admin's look-over.</param>
internal sealed record DemoLiveWall(Dictionary<Guid, Guid> Holds, Dictionary<Guid, DemoPanel> Panels, bool PhotoWithheld);
