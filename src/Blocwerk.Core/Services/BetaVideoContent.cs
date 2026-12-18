namespace Blocwerk.Core.Services;

/// <summary>
/// A stored blob (clip or poster frame) together with the content type to serve it as.
/// </summary>
public record BetaVideoContent(byte[] Data, string ContentType)
{
    /// <summary>Gets a value indicating whether it was read as a visitor of a public wall: the answer must not be kept by anyone.</summary>
    public bool ForVisitor { get; init; }
}
