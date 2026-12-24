// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.PanelCrop;

/// <summary>A rectangle a photo cannot be cropped to, in words for the person cropping.</summary>
public sealed class PanelCropRectException(string message) : UserFacingException(message);
