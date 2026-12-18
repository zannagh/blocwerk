// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>
/// A beta video a visit may watch: only clips whose uploader shares their info are listed, so the author is always a
/// named person. A clip of anyone else is not mentioned at all, not even as a count.
/// </summary>
/// <param name="Id">The clip's id, as the playback routes take it.</param>
/// <param name="Author">The uploader, by name.</param>
/// <param name="HasThumbnail">True when the clip has a poster frame.</param>
/// <param name="HasHls">True when the clip can be streamed as HLS.</param>
public sealed record PublicVideo(Guid Id, VisitorIdentity Author, bool HasThumbnail, bool HasHls);
