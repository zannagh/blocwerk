// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>An account a gym can be handed to.</summary>
/// <param name="Id">The account.</param>
/// <param name="Name">The name it shows.</param>
/// <param name="CreatedAt">Since when it exists, to tell two of one name apart.</param>
public sealed record GymHandOverPerson(Guid Id, string Name, DateTimeOffset CreatedAt);
