namespace Blocwerk.Core.Configuration;

/// <summary>A company whose servers Blocwerk may run on, as the privacy page names it.</summary>
/// <param name="Name">The company.</param>
/// <param name="Address">Its postal address.</param>
public sealed record HostingProvider(string Name, string Address)
{
    /// <summary>
    /// The providers Blocwerk may run on, depending on availability. All of them run their servers in Germany and act
    /// as processors under a data processing agreement.
    /// </summary>
    public static IReadOnlyList<HostingProvider> All { get; } =
    [
        new("IONOS SE", "Elgendorfer Str. 57, 56410 Montabaur"),
        new("Hetzner Online GmbH", "Industriestr. 25, 91710 Gunzenhausen"),
    ];
}
