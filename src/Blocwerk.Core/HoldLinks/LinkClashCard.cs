// <copyright file="LinkClashCard.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Core.HoldLinks;

/// <summary>
/// A link a wall update kept over another one it dropped, because together they would give a hold two links to one
/// photo. The look-over asks about <paramref name="Kept"/>; "two holds" takes it apart and links the dropped one again.
/// </summary>
/// <param name="Kept">The link that stays, as stored (hold A, hold B).</param>
/// <param name="DroppedHoldId">The end of the dropped link that the kept link does not share.</param>
internal sealed record LinkClashCard((Guid A, Guid B) Kept, Guid DroppedHoldId);
