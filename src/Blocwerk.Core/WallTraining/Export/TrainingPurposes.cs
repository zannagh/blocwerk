// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>
/// What a confirmed photo may be trained for, by the statement its owner accepted for that version. The first statement
/// named the hold detector alone, so a photo confirmed under it never goes into outline or direction training.
/// </summary>
public static class TrainingPurposes
{
    public const string Holds = "holds";
    public const string Outlines = "outlines";
    public const string Directions = "directions";

    /// <summary>The first <see cref="TrainingStatement.Version"/> that names all three.</summary>
    public const int AllThreeFrom = 2;

    public static readonly IReadOnlyList<string> HoldsAlone = [Holds];

    private static readonly IReadOnlyList<string> AllThree = [Holds, Outlines, Directions];

    /// <summary>The purposes of a photo; a statement that is not known allows only the first.</summary>
    /// <param name="statementVersion">The version accepted with the bundle.</param>
    /// <returns>What it may be trained for.</returns>
    public static IReadOnlyList<string> Of(int? statementVersion) => statementVersion >= AllThreeFrom ? AllThree : HoldsAlone;
}
