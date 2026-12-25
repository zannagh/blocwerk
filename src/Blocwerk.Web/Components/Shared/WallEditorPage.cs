// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>What the page around the wall editor offers in the editor's own rows, because the editor fills the window.</summary>
/// <param name="Photo">Which photo of the wall this is, from 1.</param>
/// <param name="Photos">How many photos the wall has.</param>
/// <param name="CanStep">Whether another photo can be opened now.</param>
/// <param name="Close">Leaves the editor.</param>
/// <param name="Step">Opens the photo this many places further.</param>
/// <param name="Crop">Crops this photo; without a delegate it is not offered.</param>
/// <param name="WallName">What the wall is called.</param>
public sealed record WallEditorPage(int Photo, int Photos, bool CanStep, EventCallback Close, EventCallback<int> Step, EventCallback Crop, string? WallName = null);
