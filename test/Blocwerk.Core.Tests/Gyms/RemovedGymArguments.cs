// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// Arguments for any method of a gym service: the deleted gym's ids by the parameter's name, and records filled the same
/// way, so that a call reaches the service's own answer and doesn't fail on a missing argument.
/// </summary>
internal static class RemovedGymArguments
{
    public static object?[] For(MethodInfo method, RemovedGymWorld w) =>
        method.GetParameters().Select(p => Value(p.ParameterType, p.Name!, p, w, 0)).ToArray();

    private static object? Value(Type wanted, string named, ParameterInfo parameter, RemovedGymWorld w, int depth)
    {
        var (type, name) = (Nullable.GetUnderlyingType(wanted) ?? wanted, named.ToLowerInvariant());
        if (type == typeof(Guid))
        {
            return name.Contains("gym") ? w.Gym.GymId
                : name.Contains("section") || name.Contains("wall") ? w.Gym.SectionId
                : name.Contains("boulder") ? w.Gym.BoulderId
                : name.Contains("user") ? w.Climber.Id : Guid.NewGuid();
        }

        if (type == typeof(string))
        {
            return name.Contains("color") ? "Red" : name.Contains("grade") ? "6A" : "Blockhaus";
        }

        if (parameter.HasDefaultValue && depth == 0)
        {
            return parameter.DefaultValue;
        }

        if (type.IsArray)
        {
            return Array.CreateInstance(type.GetElementType()!, 0);
        }

        if (type.IsGenericType && type.IsInterface)
        {
            return type.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>)
                ? Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(type.GetGenericArguments()))
                : Array.CreateInstance(type.GetGenericArguments()[0], 0);
        }

        if (type.IsValueType)
        {
            return Activator.CreateInstance(type);
        }

        var build = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).FirstOrDefault();
        return build is null || depth > 3
            ? null
            : build.Invoke(build.GetParameters().Select(p => Value(p.ParameterType, p.Name!, p, w, depth + 1)).ToArray());
    }
}
