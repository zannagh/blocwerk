// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>What a person fills in to ask for a gym.</summary>
/// <param name="Name">The gym's name.</param>
/// <param name="Address">Its address, or only the town.</param>
/// <param name="Website">Optional; an http or https address.</param>
/// <param name="Relation">What they have to do with the gym.</param>
/// <param name="Reason">Why it should be added; required.</param>
public sealed record GymRequestDraft(string? Name, string? Address, string? Website, GymRelation Relation, string? Reason);
