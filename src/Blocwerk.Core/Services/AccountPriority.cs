// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>
/// An account's job priority: <paramref name="Stored"/> is null while nobody set one, and <paramref name="Default"/> is what
/// counts then.
/// </summary>
public sealed record AccountPriority(string Name, int? Stored, int Default);
