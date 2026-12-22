// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>
/// A person as one visit shows them. It carries no user id. A person who does not share their info reads under a made-up
/// name with <see cref="Hidden"/> set (the page draws a "hidden" pill), and nothing tells whether they have a picture.
/// </summary>
/// <param name="Name">The person's name when they share it, otherwise this visit's pseudonym.</param>
/// <param name="Hidden">True when the name is a pseudonym.</param>
/// <param name="AvatarHandle">This visit's opaque handle of the person's picture, or null when they have none or do not share their info.</param>
public sealed record VisitorIdentity(string Name, bool Hidden, string? AvatarHandle);
