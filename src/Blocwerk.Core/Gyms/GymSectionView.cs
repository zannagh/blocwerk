// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>One section of a gym, as the gym's own people see it.</summary>
/// <param name="Id">The section.</param>
/// <param name="Name">Its name.</param>
/// <param name="IsArchived">Whether it is archived: kept with all that was written there, and closed for anything new.</param>
/// <param name="Boulders">How many boulders stand there now.</param>
public sealed record GymSectionView(Guid Id, string Name, bool IsArchived, int Boulders);
