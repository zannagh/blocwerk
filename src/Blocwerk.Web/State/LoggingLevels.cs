// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Serilog;
using Serilog.Events;

namespace Blocwerk.Web.State;

/// <summary>
/// Log levels per category, from the standard <c>Logging:LogLevel</c> configuration section, i.e. environment variables
/// such as <c>Logging__LogLevel__Default=Information</c> or <c>Logging__LogLevel__Microsoft.AspNetCore.Components.Server.Circuits=Debug</c>
/// (Serilog is the one log pipeline, so it reads that section itself). The defaults below apply where the section says
/// nothing. A category's level also covers the categories below it; the longest name wins.
/// </summary>
public static class LoggingLevels
{
    public const string Circuits = "Microsoft.AspNetCore.Components.Server.Circuits";

    /// <summary>Where Kestrel quotes a malformed request line or header. A plain name, not a type's.</summary>
    public const string KestrelBadRequests = "Microsoft.AspNetCore.Server.Kestrel.BadRequests";

    /// <summary>
    /// Framework categories whose Debug or Trace lines hold what a visitor sent (the arguments of a call, a value that does
    /// not parse) or the secret half of a circuit's id. They log at Information at the lowest, whatever is configured for them or for a category above.
    /// </summary>
    public static readonly IReadOnlyList<string> NeverBelowInformation =
    [
        "Microsoft.AspNetCore.Components.Server.CircuitDisconnectMiddleware",
        "Microsoft.AspNetCore.Components.Server.ComponentHub",
        Circuits + ".CircuitHost",
        "Microsoft.AspNetCore.Http.RequestDelegateFactory",
        "Microsoft.AspNetCore.Mvc.Infrastructure.ControllerActionInvoker",
        KestrelBadRequests,
        "Microsoft.AspNetCore.SignalR.Internal.DefaultHubDispatcher",
    ];

    /// <summary>
    /// The Circuits namespace has its own entry so that it stays at Warning when Microsoft.AspNetCore is lowered: at Debug it
    /// logs per UI message. A circuit's life is logged by <see cref="CircuitLifecycleLogHandler"/>.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, LogEventLevel> Defaults = new Dictionary<string, LogEventLevel>
    {
        ["Default"] = LogEventLevel.Information,
        ["Microsoft.EntityFrameworkCore"] = LogEventLevel.Warning,
        ["Microsoft.AspNetCore"] = LogEventLevel.Warning,
        ["Microsoft.AspNetCore.Hosting.Diagnostics"] = LogEventLevel.Information,
        ["Microsoft.Hosting.Lifetime"] = LogEventLevel.Information,
        [Circuits] = LogEventLevel.Warning,
    };

    public static LoggerConfiguration Apply(LoggerConfiguration logger, IConfiguration configuration)
    {
        var levels = Resolve(configuration);
        logger.MinimumLevel.Is(levels["Default"]);
        foreach (var (category, level) in levels.Where(l => l.Key != "Default"))
        {
            logger.MinimumLevel.Override(category, level);
        }

        return logger;
    }

    /// <summary>The defaults overlaid with the configured section, then <see cref="NeverBelowInformation"/>.</summary>
    public static Dictionary<string, LogEventLevel> Resolve(IConfiguration configuration)
    {
        var levels = Defaults.ToDictionary(d => d.Key, d => d.Value);
        foreach (var entry in configuration.GetSection("Logging:LogLevel").GetChildren())
        {
            // Serilog trims the name, so it is compared trimmed here too.
            var category = entry.Key.Trim();
            if (category.Length > 0 && TryParse(entry.Value, out var level))
            {
                levels[category] = level;
            }
        }

        foreach (var category in NeverBelowInformation)
        {
            RaiseToInformation(levels, category);
        }

        return levels;
    }

    private static void RaiseToInformation(Dictionary<string, LogEventLevel> levels, string category)
    {
        if (LevelOf(levels, category) < LogEventLevel.Information)
        {
            levels[category] = LogEventLevel.Information;
        }

        foreach (var below in levels.Where(l => Covers(category, l.Key) && l.Value < LogEventLevel.Information).ToList())
        {
            levels[below.Key] = LogEventLevel.Information;
        }
    }

    /// <summary>The level a category logs at: that of the longest name covering it, as Serilog picks it.</summary>
    private static LogEventLevel LevelOf(Dictionary<string, LogEventLevel> levels, string category) =>
        levels
            .Where(l => Covers(l.Key, category))
            .OrderByDescending(l => l.Key.Length)
            .Select(l => l.Value)
            .FirstOrDefault(levels["Default"]);

    private static bool Covers(string category, string other) =>
        other == category || other.StartsWith(category + ".", StringComparison.Ordinal);

    private static bool TryParse(string? value, out LogEventLevel level)
    {
        level = LogEventLevel.Information;
        switch (value?.Trim().ToLowerInvariant())
        {
            case "trace": level = LogEventLevel.Verbose; return true;
            case "debug": level = LogEventLevel.Debug; return true;
            case "information": level = LogEventLevel.Information; return true;
            case "warning": level = LogEventLevel.Warning; return true;
            case "error": level = LogEventLevel.Error; return true;
            case "critical": level = LogEventLevel.Fatal; return true;
            default: return false;
        }
    }
}
