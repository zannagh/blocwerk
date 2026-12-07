namespace Blocwerk.Core.Services.TopLogger;

/// <summary>
/// Strongly typed configuration for the vendored TopLogger GraphQL client.
/// Bound from configuration and registered as a singleton (no <c>IOptions</c>
/// indirection). Tokens are not held here — they live per-user in the
/// <see cref="ITopLoggerTokenStore"/>.
/// </summary>
public sealed class TopLoggerSettings
{
    private HashSet<Guid>? listedUsers;
    private string users = string.Empty;

    /// <summary>
    /// Who may use the import (<c>TopLogger:Mode</c>, env <c>TOPLOGGER__MODE</c>). Off by default: the import uses an
    /// unofficial API, and TopLogger could block accounts for it (docs/toplogger.md).
    /// </summary>
    public TopLoggerMode Mode { get; set; } = TopLoggerMode.Off;

    /// <summary>
    /// Comma-separated user ids for <see cref="TopLoggerMode.Listed"/> (<c>TopLogger:Users</c>, env
    /// <c>TOPLOGGER__USERS</c>).
    /// </summary>
    public string Users
    {
        get => users;
        set
        {
            users = value ?? string.Empty;
            listedUsers = null;
        }
    }

    /// <summary>The ids in <see cref="Users"/>. Throws on an entry that is not a user id.</summary>
    public IReadOnlySet<Guid> ListedUsers => listedUsers ??= users
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(entry => Guid.TryParse(entry, out var id)
            ? id
            : throw new InvalidOperationException($"TOPLOGGER__USERS: '{entry}' is not a user id."))
        .ToHashSet();

    /// <summary>Whether this account sees and may use the import.</summary>
    public bool Allows(Guid userId) =>
        Mode == TopLoggerMode.On || (Mode == TopLoggerMode.Listed && ListedUsers.Contains(userId));

    /// <summary>
    /// The GraphQL endpoint the client posts operations to.
    /// </summary>
    public string GraphQlUrl { get; set; } = "https://api.toplogger.nu/graphql";

    /// <summary>
    /// The browser-like User-Agent sent with every request.
    /// </summary>
    public string UserAgent { get; set; } =
        "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 " +
        "(KHTML, like Gecko) Version/17.0 Safari/605.1.15";

    /// <summary>
    /// Minimum interval enforced between two outgoing requests.
    /// </summary>
    public TimeSpan MinRequestInterval { get; set; } = TimeSpan.FromMilliseconds(1500);

    /// <summary>
    /// Maximum random jitter added on top of <see cref="MinRequestInterval"/>.
    /// </summary>
    public TimeSpan MaxJitter { get; set; } = TimeSpan.FromMilliseconds(750);
}
