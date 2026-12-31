// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Jobs.Priority;

/// <summary>When a piece of work was put in line, and who asked for it (null: the app itself).</summary>
public sealed record WorkTicket(DateTimeOffset QueuedAt, Guid? AskedBy);
