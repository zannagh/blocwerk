// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Controllers;

/// <summary>What the companion app sends about a boulder in a section: to add one, or what it is from now on.</summary>
/// <param name="ClientRequestId">The app's replay key for an add; a change takes none.</param>
/// <param name="Grade">A Font or V grade; left out of a change, the grade stays.</param>
/// <param name="HoldColor">One of <see cref="SectionColors.Keys"/>.</param>
/// <param name="Name">A name, or null: it is then called by its colour.</param>
/// <param name="SetOn">The day it was set, or null.</param>
/// <param name="Rule">A rule of its own, or null.</param>
public sealed record DeviceSectionBoulderRequest(
    Guid? ClientRequestId, string? Grade, string? HoldColor, string? Name, DateOnly? SetOn, string? Rule)
{
    /// <summary>The service's shape; a colour left out is one that is not offered.</summary>
    public SectionBoulderInput ToInput() => new(Grade, HoldColor ?? string.Empty, Name, SetOn, Rule);
}
