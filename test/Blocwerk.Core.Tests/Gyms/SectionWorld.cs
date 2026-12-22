// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What <see cref="SectionKit.WorldAsync"/> made. The owner owns the gym, and so the section's row.</summary>
internal sealed record SectionWorld(Guid GymId, User Owner, User Moderator, Guid SectionId, Guid BoulderId);
