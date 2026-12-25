// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Blocwerk.Core.Assets.Partition;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// The services of a rendered guest page: the given ones are real, and every other service of the app is a recording
/// stand-in, so a test can tell which member services the page called.
/// </summary>
internal sealed class GuestPageServices(IServiceProvider given) : IServiceProvider
{
    private readonly ConcurrentDictionary<Type, object?> made = new();
    private readonly FixedPartitionKey key = new(1);

    /// <summary>Gets the app services the page called that were not given, as "Service.Member".</summary>
    public IEnumerable<string> Called => made.Where(m => m.Key.IsInterface && m.Value is not null)
        .SelectMany(m => m.Value!.ReceivedCalls().Select(c => $"{m.Key.Name}.{c.GetMethodInfo().Name}")).Distinct().Order();

    public object? GetService(Type type) => given.GetService(type) ?? (type == typeof(ICachePartitionKey) ? key : made.GetOrAdd(type, Make));

    private object? Make(Type type)
    {
        var known = type.Namespace?.StartsWith("Blocwerk", StringComparison.Ordinal) == true
            || type == typeof(Microsoft.JSInterop.IJSRuntime)
            || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Microsoft.Extensions.Logging.ILogger<>));
        if (!known)
        {
            return null;
        }

        return type.IsInterface ? Substitute.For([type], []) : ActivatorUtilities.CreateInstance(this, type);
    }
}
