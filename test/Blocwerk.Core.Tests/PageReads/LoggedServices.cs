// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Blocwerk.Core.Assets.Partition;
using Blocwerk.Core.Data;
using Blocwerk.Core.Tests.Public;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.PageReads;

/// <summary>
/// The services of a rendered page: the given ones, else a stand-in or the real class. Calls into the app's interface
/// services and into the context factory (what concrete readers open) are logged.
/// </summary>
internal sealed class LoggedServices(IServiceProvider given, CallLog log) : IServiceProvider
{
    private readonly ConcurrentDictionary<Type, object?> made = new();
    private readonly FixedPartitionKey key = new(1);

    public object? GetService(Type type) => made.GetOrAdd(type, Make);

    private object? Make(Type type)
    {
        var service = given.GetService(type) ?? (type == typeof(ICachePartitionKey) ? key : Fallback(type));
        var logged = type == typeof(IDbContextFactory<BlocwerkDbContext>)
            || (type.IsInterface && type.Namespace?.StartsWith("Blocwerk", StringComparison.Ordinal) == true);
        return service is not null && logged ? LoggingProxy.Over(type, service, log.Add) : service;
    }

    private object? Fallback(Type type)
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
