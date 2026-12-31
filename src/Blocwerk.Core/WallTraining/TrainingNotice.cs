// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// What a person reads once before they use Wall Training: what their photos are used for. The website and the app show
/// this same text. A changed text gets a new <see cref="Version"/> and is then shown to everybody again
/// (a test holds the text to its version).
/// </summary>
public static class TrainingNotice
{
    public const int Version = 3;

    public const string Title = "What your photos are used for";

    public static readonly IReadOnlyList<TrainingNoticeSection> Sections =
    [
        new("What for", "Your photos train Blocwerk's models that read wall photos: they find the holds, their outlines and the direction to pull on them. The trained models may be public. Your photos are not published."),
        new("What is used", "The photo, the outlines of the holds, the direction to pull on them and what you corrected. Where and when the photo was taken is removed when you upload it. Your name and the name of a wall are not part of it, unless you name yourself as the author to credit. What is written on the wall stays readable."),
        new("Who sees it", "Only you, until you confirm a photo. Then the administrators of this server look at it and decide whether it is used. They do not see who sent it. If you did not take the photo yourself, they see what you wrote about the permission or the licence, with the names in it."),
        new("People", "Mark people in the photo before you confirm it. They are painted grey before an administrator sees it."),
        new("Without an account", "Your photos then belong to this browser: a cookie finds them again, and only with it can you look at them or take one back. 30 days after your last visit they are deleted, except those an administrator approved: of those the approved copy and its labels stay, and can then no longer be taken back. If you sign in on this browser, you are asked whether to move your photos to your account."),
        new("Taking a photo back", "You can withdraw a photo at any time. It is deleted from this server at once and left out of later training downloads. Backups keep it until they expire, and copies downloaded before stay. Of a photo you confirmed a short fingerprint stays, to recognise similar photos; the photo cannot be made from it. A model that was already trained keeps what it learned."),
    ];
}
