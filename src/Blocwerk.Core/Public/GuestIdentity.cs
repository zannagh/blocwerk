// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>A person as a guest page shows them: a name and nothing that points at an account.</summary>
/// <param name="Name">The real name of somebody who shares their info, otherwise this visit's made-up one.</param>
/// <param name="MadeUp">True for a made-up name.</param>
public sealed record GuestIdentity(string Name, bool MadeUp);
