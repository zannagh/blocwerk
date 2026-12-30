// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining.Walls;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>A wall's switch "Offer this wall's photos for training", as the wall's owner sees it.</summary>
/// <param name="On">Whether the owner agreed.</param>
/// <param name="Since">When, while it is on.</param>
/// <param name="TextChanged">On, but with an older text: photos are made again only once the owner agreed to this one.</param>
/// <param name="CanSwitchOn">Whether the owner may use Wall Training. Switching off is always possible.</param>
/// <param name="Photos">The training photos made from this wall, which switching off takes back.</param>
/// <param name="Text">What the owner agrees to: show it before switching on.</param>
/// <param name="Notice">What the owner has to read before that, as in the overview; null once they read it.</param>
/// <param name="Facts">What is used and what is not: show it beside the switch.</param>
public sealed record DeviceTrainingWall(
    bool On,
    DateTimeOffset? Since,
    bool TextChanged,
    bool CanSwitchOn,
    int Photos,
    DeviceTrainingWallText Text,
    DeviceTrainingNotice? Notice,
    DeviceTrainingWallFacts Facts)
{
    internal static DeviceTrainingWall From(TrainingWallConsentState state, bool noticeUnread) => new(
        state.On,
        state.Since,
        state.TextChanged,
        state.CanSwitchOn,
        state.Photos,
        DeviceTrainingWallText.Current,
        noticeUnread ? DeviceTrainingNotice.Current : null,
        DeviceTrainingWallFacts.Current);
}
