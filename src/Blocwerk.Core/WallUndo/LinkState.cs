// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.WallUndo;

/// <summary>One link between two holds that are the same hold on two panels.</summary>
public sealed record LinkState(Guid A, Guid B, HoldLinkKind Kind, DateTimeOffset At)
{
    /// <summary>Gets the two ends in a fixed order.</summary>
    public (Guid, Guid) Key() => KeyOf(A, B);

    /// <summary>The two ends in a fixed order.</summary>
    public static (Guid, Guid) KeyOf(Guid a, Guid b) => a.CompareTo(b) <= 0 ? (a, b) : (b, a);
}
