// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// What the builder's script hears of a save. Not <see cref="Stored"/>: somebody else was first, named here, or the
/// server refused it, with <see cref="Refused"/> as its sentence.
/// </summary>
public sealed record GymMapSaveAnswer(bool Stored, int Revision, string? ChangedBy, DateTimeOffset? ChangedAt, string? Refused);
