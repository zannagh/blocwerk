namespace Blocwerk.Authentication.Services;

/// <summary>One user's counted step-up tries inside the current window.</summary>
public sealed record AccountReauthFailures(int Count, DateTimeOffset WindowEndsAt);
