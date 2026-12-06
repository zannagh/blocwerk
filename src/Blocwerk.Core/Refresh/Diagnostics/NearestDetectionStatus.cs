// <copyright file="NearestDetectionStatus.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Core.Refresh.Diagnostics;

/// <summary>What became of a kept hold's nearest detection, when the update does not leave it out (then: the discard reason).</summary>
public static class NearestDetectionStatus
{
    public const string PairedWithAnother = "paired with another old hold";

    public const string PairAskedByScanCheck = "not paired (its pair with another old hold was asked by the scan check)";

    public const string NotPaired = "not paired";

    public const string OwnPair = "the hold's own pair";
}
