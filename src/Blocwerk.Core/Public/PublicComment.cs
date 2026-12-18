// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>
/// A comment as one visit shows it. A comment by someone who shares their info is whole. Any other comment is a
/// skeleton: who wrote it is a pseudonym, and of what they wrote only <see cref="Skeleton"/> is sent, one of three block
/// widths. Its text, its length, its time and its id are not in the answer at all (null fields are not written).
/// </summary>
/// <param name="Author">The visit's identity of the author; never a user id.</param>
/// <param name="Id">The comment's id, for a whole comment only.</param>
/// <param name="Text">The text, for a whole comment only.</param>
/// <param name="At">When it was written, for a whole comment only.</param>
/// <param name="Skeleton">1, 2 or 3 for a skeleton, otherwise null.</param>
public sealed record PublicComment(VisitorIdentity Author, Guid? Id, string? Text, DateTimeOffset? At, int? Skeleton);
