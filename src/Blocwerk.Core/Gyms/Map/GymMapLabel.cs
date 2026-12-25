// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>A word written on a floor.</summary>
public sealed record GymMapLabel(Guid Id, string Text, double X, double Y);
