using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services;

/// <summary>
/// Everything the carousel needs about one beta video — deliberately without the blob, so
/// listing a boulder's betas never loads the clips themselves. <see cref="OnlyForUploader"/>: the file could not be
/// freed of what the phone wrote into it, so nobody else sees the clip. <see cref="UnconvertedForUploader"/>: the file is
/// clean but could not be converted, and in a gym's section, where this is ever set, nobody else sees the clip then.
/// </summary>
public record BetaVideoInfo(
    Guid Id,
    Guid BoulderId,
    Guid UploadedByUserId,
    string UploaderName,
    DateTimeOffset CreatedAt,
    string ContentType,
    long SizeBytes,
    bool HasThumbnail,
    bool HasHls,
    BetaVideoEncodingStatus EncodingStatus,
    Guid WallId = default,
    string? ThumbnailSha = null,
    bool OnlyForUploader = false,
    bool UnconvertedForUploader = false);
