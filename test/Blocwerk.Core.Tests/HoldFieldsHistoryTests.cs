// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Tests;

/// <summary>The editor's undo knows every stored field of a hold, so a new one cannot be forgotten.</summary>
public sealed class HoldFieldsHistoryTests
{
    private static readonly string[] Navigation = [nameof(Hold.Wall), nameof(Hold.WallPanel), nameof(Hold.BoulderHolds)];

    public static TheoryData<string> StoredFields()
    {
        var fields = new TheoryData<string>();
        foreach (var property in typeof(Hold).GetProperties()
            .Where(p => p.CanWrite && p.GetCustomAttribute<NotMappedAttribute>() is null && !Navigation.Contains(p.Name)))
        {
            fields.Add(property.Name);
        }

        return fields;
    }

    [Theory]
    [MemberData(nameof(StoredFields))]
    public void AStoredFieldIsComparedAndWrittenBack(string name)
    {
        var property = typeof(Hold).GetProperty(name)!;
        var changed = new Hold { Id = Guid.Empty };
        var plain = changed.Clone();
        property.SetValue(changed, Other(property.PropertyType, property.GetValue(plain)));

        Assert.Equal([name], HoldFields.Differences(plain, changed));
        Assert.False(HoldFields.Same(plain, changed));
        HoldFields.Write(changed, plain);
        Assert.True(HoldFields.Same(plain, changed));
    }

    [Fact]
    public void OutlinesAreComparedByValueAndWrittenAsCopies()
    {
        var from = new Hold { ShapePoints = ShapePoint.DefaultOctagon(0.1), ShapeHoles = [ShapePoint.DefaultOctagon(0.02)] };
        var to = from.Clone();
        Assert.True(HoldFields.Same(from, to));

        HoldFields.Write(from, to);
        to.ShapePoints![0].Dx += 0.01;
        to.ShapeHoles![0][0].Dx += 0.01;

        Assert.Equal(["ShapeHoles", "ShapePoints"], HoldFields.Differences(from, to).Order());
        Assert.Equal(["Dx", "Dy"], typeof(ShapePoint).GetProperties().Select(p => p.Name).Order());
    }

    private static object Other(Type type, object? now)
    {
        var plain = Nullable.GetUnderlyingType(type) ?? type;
        if (plain == typeof(Guid))
        {
            return Guid.NewGuid();
        }

        if (plain == typeof(string))
        {
            return "other";
        }

        if (plain == typeof(bool))
        {
            return now is not true;
        }

        if (plain.IsEnum)
        {
            return Enum.GetValues(plain).Cast<object>().First(v => !v.Equals(now));
        }

        if (plain == typeof(List<ShapePoint>))
        {
            return ShapePoint.DefaultOctagon(0.3);
        }

        if (plain == typeof(List<List<ShapePoint>>))
        {
            return new List<List<ShapePoint>> { ShapePoint.DefaultOctagon(0.3) };
        }

        return Convert.ChangeType(Convert.ToDouble(now ?? 0) + 7, plain);
    }
}
