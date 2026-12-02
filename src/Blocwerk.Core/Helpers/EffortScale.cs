// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Helpers;

/// <summary>The effort rating of an activity: 1 to 10, the scale Apple uses, in four named bands.</summary>
public static class EffortScale
{
    public const int Min = 1;

    public const int Max = 10;

    public static bool IsValid(int effort) => effort is >= Min and <= Max;

    /// <summary>The band's name: 1-3 Easy, 4-6 Moderate, 7-8 Hard, 9-10 All Out.</summary>
    public static string Word(int effort) => effort switch
    {
        <= 3 => "Easy",
        <= 6 => "Moderate",
        <= 8 => "Hard",
        _ => "All Out",
    };

    /// <summary>The rating as a short label, for example "Effort 7 · Hard".</summary>
    public static string Label(int effort) => $"Effort {effort} · {Word(effort)}";
}
