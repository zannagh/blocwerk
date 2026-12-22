using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// A short "this is how it goes" clip somebody uploaded for a boulder.
/// </summary>
/// <remarks>
/// New clips live on disk (see <c>IBetaVideoStorage</c>); <see cref="StoragePath"/> holds the file
/// name and the clip is streamed from there, so large uploads never sit whole in memory. Legacy
/// rows created before that change still carry their bytes in <see cref="Data"/> (Postgres
/// <c>bytea</c>) — read sites must project the columns they need rather than materialising this
/// entity, or a list query would drag every legacy clip into memory.
/// </remarks>
public class BetaVideo
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid BoulderId { get; set; }

    [ForeignKey(nameof(BoulderId))]
    public Boulder Boulder { get; set; } = null!;

    public Guid UploadedByUserId { get; set; }

    [ForeignKey(nameof(UploadedByUserId))]
    public User UploadedBy { get; set; } = null!;

    [Required]
    [MaxLength(64)]
    public required string ContentType { get; set; }

    /// <summary>The original file name, kept only so a download has something sensible to be called.</summary>
    [MaxLength(256)]
    public string? FileName { get; set; }

    public long SizeBytes { get; set; }

    /// <summary>File name of the clip in the beta-video store. Null only for legacy in-database clips.</summary>
    [MaxLength(512)]
    public string? StoragePath { get; set; }

    /// <summary>Legacy in-database clip bytes. Null for clips stored on disk (the current path).</summary>
    public byte[]? Data { get; set; }

    /// <summary>
    /// A JPEG poster frame grabbed in the browser before upload (see wwwroot/js/beta-video.js).
    /// Null when the browser could not decode the clip; the carousel then falls back to a
    /// placeholder tile rather than pulling the whole video down to draw a thumbnail.
    /// </summary>
    public byte[]? Thumbnail { get; set; }

    /// <summary>SHA-256 of <see cref="Thumbnail"/>, kept by <c>ContentHashStamp</c> on every save; null without bytes or before the backfill.</summary>
    public byte[]? ThumbnailSha256 { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Where this clip is in the normalize-to-web-safe pipeline. New uploads start at
    /// <see cref="BetaVideoEncodingStatus.Pending"/> and the background normalizer drives them to
    /// <see cref="BetaVideoEncodingStatus.Ready"/>; the player only renders a &lt;video&gt; once ready.
    /// </summary>
    public BetaVideoEncodingStatus EncodingStatus { get; set; } = BetaVideoEncodingStatus.Pending;

    /// <summary>
    /// Whether an HLS adaptive-bitrate ladder (master.m3u8 + variant playlists + segments) has been
    /// produced for this clip and lives in the beta-video store under this clip's id. True only once a
    /// <see cref="BetaVideoEncodingStatus.Ready"/> normalize also succeeded at building the ladder;
    /// existing rows and clips whose ladder failed stay false and fall back to the progressive MP4.
    /// </summary>
    public bool HasHls { get; set; }

    /// <summary>When the normalizer last produced a web-safe rendition of this clip. Null until it has.</summary>
    public DateTimeOffset? LastEncodedUtc { get; set; }

    /// <summary>
    /// When the file (and the preview) was freed of what the recording device wrote into it, such as the place. Null: not
    /// known to be clean, so no stranger gets it (<see cref="Access.BetaVideoGrants"/>). Speaks of the file in
    /// <see cref="StoragePath"/> and is only ever written together with it.
    /// </summary>
    public DateTimeOffset? MetadataRemovedAt { get; set; }

    /// <summary>
    /// Whether the wall's members keep the file although it is not known to be clean: true for the clips from before the
    /// cleaning, which they have had all along, until cleaning one was tried and did not work. Never true for a new clip.
    /// </summary>
    public bool MembersKeepUncleaned { get; set; }

    /// <summary>The last ffmpeg failure for this clip, if any. Cleared on a successful encode.</summary>
    [MaxLength(1024)]
    public string? EncodingError { get; set; }
}
