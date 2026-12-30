// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.WebUtilities;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>
/// Follows a method's compiled calls through its own assembly, async bodies and lambdas included, to see whether it makes a
/// <see cref="MultipartReader"/>. Calls through an interface are not followed.
/// </summary>
internal static class MultipartCalls
{
    private const byte TwoBytes = 0xFE;

    private static readonly Dictionary<short, OpCode> Codes = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(c => c.Value);

    /// <summary>Whether the method, or one it calls, makes a multipart reader.</summary>
    /// <param name="method">The method to start from.</param>
    /// <returns>True when it does.</returns>
    public static bool ReachReader(MethodBase method)
    {
        var seen = new HashSet<int> { method.MetadataToken };
        var open = new Stack<MethodBase>([method]);
        while (open.TryPop(out var next))
        {
            foreach (var called in Calls(next))
            {
                if (called.IsConstructor && called.DeclaringType == typeof(MultipartReader))
                {
                    return true;
                }

                if (called.Module == method.Module && seen.Add(called.MetadataToken))
                {
                    open.Push(called);
                }
            }
        }

        return false;
    }

    private static IEnumerable<MethodBase> Calls(MethodBase method)
    {
        // The body of an async method or an iterator stands in a type of its own.
        if (method.GetCustomAttribute<StateMachineAttribute>() is { } machine
            && machine.StateMachineType.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) is { } body)
        {
            yield return body;
        }

        var il = method.GetMethodBody()?.GetILAsByteArray() ?? [];
        var typeArguments = method.DeclaringType is { IsGenericType: true } type ? type.GetGenericArguments() : null;
        var methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;
        for (var at = 0; at < il.Length;)
        {
            var code = il[at] == TwoBytes ? Codes[unchecked((short)((TwoBytes << 8) | il[at + 1]))] : Codes[il[at]];
            at += code.Size;
            if (code.OperandType == OperandType.InlineMethod
                && method.Module.ResolveMethod(BitConverter.ToInt32(il, at), typeArguments, methodArguments) is { } called)
            {
                yield return called;
            }

            at += OperandSize(code.OperandType, il, at);
        }
    }

    private static int OperandSize(OperandType type, byte[] il, int at) => type switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, at)),
        _ => 4,
    };
}
