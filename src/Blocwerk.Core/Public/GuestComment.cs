// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>A comment as a guest of a public wall reads it. It carries no id and no time of day.</summary>
/// <param name="Author">Who wrote it, as this visit shows them.</param>
/// <param name="Text">The text, without anybody's name who is not shown by it (<see cref="GuestTextCleaner"/>).</param>
/// <param name="On">The day (UTC) it was written.</param>
public sealed record GuestComment(GuestIdentity Author, string Text, DateOnly On);
