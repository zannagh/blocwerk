// <copyright file="LookOverGroup.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.LookOver;

namespace Blocwerk.Web.Components.Shared.LookOver;

/// <summary>
/// One grouped question about holds the update could not find, as the list and the card deck both ask it. The deck
/// asks it where its first hold would be asked.
/// </summary>
/// <param name="Kind">Which question.</param>
/// <param name="Findings">Its holds, in the order they are asked (at least two).</param>
public sealed record LookOverGroup(LookOverGroupKind Kind, IReadOnlyList<LookOverFindingView> Findings)
{
    /// <summary>Gets the finding whose place in the deck the group takes.</summary>
    public LookOverFindingView First => Findings[0];
}
