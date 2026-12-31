// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.WallTraining;

/// <summary>Who an upload is for; a visitor's first one brings the guest and its secret, stored with the photo.</summary>
internal sealed record TrainingUploader(TrainingOwner Owner, TrainingGuest? NewGuest = null, string? Secret = null);
