// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Why a training session is not taken, in words for the person who trained: the app shows them as they are.</summary>
internal static class TrainingRefusals
{
    /// <summary>What is wrong with a hangboard session; null when nothing is.</summary>
    public static string? Hangboard(int edgeSizeMm, double seconds, int sets) =>
        edgeSizeMm <= 0 ? "The edge must be at least 1 mm deep."
        : sets <= 0 ? "There is no finished set in it."
        : seconds is not > 0 ? "The hanging time must be more than 0 seconds."
        : null;

    /// <summary>What is wrong with a pull-up session; null when nothing is.</summary>
    public static string? Pullups(int repetitions, int sets) =>
        sets <= 0 ? "There is no finished set in it."
        : repetitions <= 0 ? "There is no pull-up in it."
        : null;
}
