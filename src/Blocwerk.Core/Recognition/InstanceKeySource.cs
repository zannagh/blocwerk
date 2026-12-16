// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Runners;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Recognition;

/// <summary>
/// The hash of the instance runner's key, however the deployment supplies it: <c>RECOGNITION__INSTANCEKEY</c>, or else the key
/// in <see cref="RecognitionQueueOptions.InstanceKeyFile"/> (generated at the first start). Shared by every start-up check that
/// must know which key the instance runner holds.
/// </summary>
public static class InstanceKeySource
{
    /// <summary>The instance key's hash, or null without a usable key (none, refused, or an unreadable key file).</summary>
    public static string? Hash(RecognitionQueueOptions options, ILogger logger) => options.InstanceKeyHash ?? KeyFileHash(options, logger);

    /// <summary>The hash of the key file's key (generated when missing) when no key is configured or refused, else null.</summary>
    private static string? KeyFileHash(RecognitionQueueOptions options, ILogger logger)
    {
        if (options.InstanceKeyRefused is not null || options.InstanceKeyFile is not { } path)
        {
            return null;
        }

        try
        {
            var key = InstanceKeyFile.ReadOrCreate(path, options.InstanceKeyFileOwner);
            if (InstanceKeyPolicy.Refusal(key) is { } why)
            {
                logger.LogWarning("The instance key in {Path} is refused ({Why}): no instance recognition runner", path, why);
                return null;
            }

            logger.LogInformation("Instance recognition key read from {Path}", path);
            return GpuRunnerTokens.Hash(key);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(
                "Cannot read or write the instance key file {Path} ({Message}): no instance recognition runner", path, ex.Message);
            return null;
        }
    }
}
