// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Recognition.Pull;

/// <summary>The model that suggests which way a climber pulls a hold. An installation without its file has none that is ready.</summary>
public interface IPullDirectionModel
{
    /// <summary>Whether the model's file is there and the one this app was made for; looked up once.</summary>
    /// <returns>True when <see cref="Estimate"/> can be asked.</returns>
    bool IsReady();

    /// <summary>The directions of some holds. It takes a while (a good part of a second for sixteen) and blocks.</summary>
    /// <param name="patches">What the model sees of each hold, one after the other: four planes of 320 by 320 bytes.</param>
    /// <param name="count">How many holds they are.</param>
    /// <returns>One estimate a hold, in the same order.</returns>
    IReadOnlyList<PullEstimate> Estimate(byte[] patches, int count);
}
