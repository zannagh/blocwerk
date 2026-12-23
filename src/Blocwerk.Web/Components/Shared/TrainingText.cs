// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>What a saved training session says about its sets. Its time and repetitions are totals over all of them.</summary>
public static class TrainingText
{
    /// <summary>"5 sets, 50 s in all".</summary>
    /// <param name="sets">How many sets.</param>
    /// <param name="total">The time hung in all of them.</param>
    public static string Hangs(int sets, TimeSpan total) => InSets(sets, $"{total.TotalSeconds:F0} s");

    /// <summary>"3 sets, 15 reps in all".</summary>
    /// <param name="sets">How many sets.</param>
    /// <param name="total">The repetitions of all of them.</param>
    public static string Pullups(int sets, int total) => InSets(sets, total == 1 ? "1 rep" : $"{total} reps");

    private static string InSets(int sets, string total) => sets == 1 ? $"1 set, {total}" : $"{sets} sets, {total} in all";
}
