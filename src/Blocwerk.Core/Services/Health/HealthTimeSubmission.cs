// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Health;

/// <summary>A workout's times as a phone sends them, with the revision of the activity it was matched against.</summary>
public sealed record HealthTimeSubmission(int Revision, DateTimeOffset Start, DateTimeOffset End, int? Effort = null);
