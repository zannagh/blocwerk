// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.WallTraining;

/// <summary>One save of the wall editor on a training photo: the holds it added, changed and deleted.</summary>
public sealed record TrainingDraftChanges(IReadOnlyList<Hold> Added, IReadOnlyList<Hold> Updated, IReadOnlyList<Guid> Deleted);
