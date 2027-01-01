// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Runtime.ExceptionServices;

namespace Blocwerk.Core.Tests.PageReads;

/// <summary>An interface service whose every method call is logged as "Service.Member" and passed on.</summary>
public class LoggingProxy : DispatchProxy
{
    private object target = null!;
    private Action<string> log = null!;
    private string name = string.Empty;

    internal static object Over(Type type, object target, Action<string> log)
    {
        var proxy = Create(type, typeof(LoggingProxy));
        var logging = (LoggingProxy)proxy;
        (logging.target, logging.log, logging.name) = (target, log, type.IsGenericType ? type.GenericTypeArguments[0].Name + "Factory" : type.Name);
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        // A property is no read: how often one is asked says nothing about the page.
        if (!targetMethod!.IsSpecialName)
        {
            log(name + "." + targetMethod.Name);
        }

        try
        {
            return targetMethod.Invoke(target, args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is { } inner)
        {
            ExceptionDispatchInfo.Throw(inner);
            throw;
        }
    }
}
