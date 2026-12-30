// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Recognition.Pull;

/// <summary>What the model says about one hold.</summary>
/// <param name="X">To the right, in photo pixels; with <paramref name="Y"/> a vector of length 1.</param>
/// <param name="Y">Down, in photo pixels.</param>
/// <param name="Certainty">0 to 20, larger is surer. A rank, not a percentage.</param>
public readonly record struct PullEstimate(double X, double Y, double Certainty);
