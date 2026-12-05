// <copyright file="TriageSpot.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Core.Services;

/// <summary>A hold's spot on a staged photo, RAW pixels.</summary>
public readonly record struct TriageSpot(double X, double Y, double RadiusPx);
