// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>A model over the size limit.</summary>
public sealed class HoldModelTooLargeException()
    : UserFacingException($"A 3D model can be at most {GlbLimits.MaxBytes / (1024 * 1024)} MB.");
