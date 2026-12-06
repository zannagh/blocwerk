// <copyright file="BoulderRef.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Core.Refresh;

/// <summary>A boulder named in an update's summary.</summary>
/// <param name="Id">The boulder.</param>
/// <param name="Name">Its name.</param>
public sealed record BoulderRef(Guid Id, string Name);
