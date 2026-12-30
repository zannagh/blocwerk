// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Walls;

/// <summary>
/// What a wall's owner agrees to with the wall's switch. A changed text gets a new <see cref="Version"/>
/// (a test holds the text to its version).
/// </summary>
public static class TrainingWallStatement
{
    public const int Version = 2;

    public const string Text =
        "I took this wall's photos, or I have permission from the people who did. They may be used to train "
        + "Blocwerk's models that read wall photos: they find the holds, their outlines and the direction to pull on them. "
        + "The trained models may be public. The photos are not published. 3D scans are not used.\n\n"
        + "Switching this on sends nothing: I choose when training photos are made, check each one and confirm it. An "
        + "administrator then decides whether it is used. If a person can be seen in a photo, I mark them before I confirm "
        + "it, so that they are painted grey before the administrator sees it.\n\n"
        + "I can switch this off at any time. That takes back every training photo made from this wall: it is deleted "
        + "from this server at once and left out of later training downloads. The same happens when the wall is deleted or "
        + "gets another owner. Backups keep the photos until they expire, and copies downloaded before stay. Of a photo I "
        + "confirmed a short fingerprint stays, to recognise similar photos; the photo cannot be made from it. A model "
        + "that was already trained keeps what it learned.";
}
