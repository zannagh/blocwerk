// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Wraps a real service so that the <c>failAt</c>-th call of one method throws instead of running, and every other call
/// goes through: a write that fails half-way, with what ran before it really written.
/// </summary>
/// <typeparam name="T">The service interface.</typeparam>
public class FailingCallProxy<T> : DispatchProxy
    where T : class
{
    private T inner = null!;
    private string method = string.Empty;
    private int failAt;
    private Exception failure = null!;
    private int calls;

    /// <summary>The real <paramref name="inner"/>, failing the <paramref name="failAt"/>-th call of <paramref name="method"/>.</summary>
    public static T Wrap(T inner, string method, int failAt, Exception failure)
    {
        var proxy = Create<T, FailingCallProxy<T>>();
        var self = (FailingCallProxy<T>)(object)proxy;
        (self.inner, self.method, self.failAt, self.failure) = (inner, method, failAt, failure);
        return proxy;
    }

    /// <inheritdoc/>
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod!.Name == method && ++calls == failAt)
        {
            throw failure;
        }

        try
        {
            return targetMethod.Invoke(inner, args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw ex.InnerException;
        }
    }
}
