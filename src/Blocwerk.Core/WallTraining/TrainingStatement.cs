// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>What a person agrees to for a photo. A changed text gets a new <see cref="Version"/>.</summary>
public static class TrainingStatement
{
    public const int Version = 2;

    public const string Text =
        "I may share this photo for training. It is used to train Blocwerk's models that read wall photos: they find the "
        + "holds, their outlines and the direction to pull on them. The trained models may be public. The photo itself is "
        + "not published. I can withdraw it, which leaves it out of later downloads; a model already trained cannot forget it.";

    /// <summary>The first text, which named the hold detector alone. Old drafts and bundles, and apps that do not say what they showed, stand on it.</summary>
    public const string FirstText =
        "I may share this photo for training. It is used to train the hold detector, and the trained model may be "
        + "public. The photo itself is not published. I can withdraw it, which leaves it out of later downloads; a model "
        + "already trained cannot forget it.";

    /// <summary>The text somebody accepted.</summary>
    /// <param name="version">Its version; null while nothing is accepted.</param>
    /// <returns>The text of that version.</returns>
    public static string TextOf(int? version) => version == 1 ? FirstText : Text;

    /// <summary>The open licences that allow changed copies and training use. Anything else counts as "other".</summary>
    public static readonly IReadOnlyList<string> OpenLicences = ["CC0", "CC BY", "CC BY-SA"];
}
