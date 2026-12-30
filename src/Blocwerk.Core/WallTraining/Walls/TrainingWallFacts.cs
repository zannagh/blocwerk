// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Walls;

/// <summary>
/// What a wall's owner is shown beside the wall's switch: what of the wall is used for training and what is not. The website
/// and the app show this same text. What the owner agrees to is <see cref="TrainingWallStatement"/>.
/// </summary>
public static class TrainingWallFacts
{
    public const string Note =
        "What is written on the wall and the room around it stay visible. The administrators of this Blocwerk server look at "
        + "every photo before it is used. The photos are not published; the trained models may be. Only you, the wall's owner, "
        + "can change this.";

    public static readonly TrainingWallFactList Used = new(
        "What is used",
        [
            "The wall photos, once you have confirmed them",
            "The outline, colour and kind of each hold, and the direction to pull on it where the wall has one",
        ]);

    public static readonly TrainingWallFactList NotUsed = new(
        "What is not",
        [
            "The name of the wall, its place or its members",
            "Boulders, comments, videos and 3D scans",
            "People you paint grey before you confirm",
        ]);
}
