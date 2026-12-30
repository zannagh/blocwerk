// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>What a person reads once before they use Wall Training: what their photos are used for.</summary>
/// <param name="Version">The version of the text; send it back once the user read it.</param>
/// <param name="Title">The title of the dialogue.</param>
/// <param name="Sections">The text, in this order.</param>
public sealed record DeviceTrainingNotice(int Version, string Title, IReadOnlyList<DeviceTrainingNoticeSection> Sections)
{
    /// <summary>The text as it is now.</summary>
    internal static DeviceTrainingNotice Current { get; } = new(
        TrainingNotice.Version,
        TrainingNotice.Title,
        [.. TrainingNotice.Sections.Select(s => new DeviceTrainingNoticeSection(s.Heading, s.Text))]);
}
