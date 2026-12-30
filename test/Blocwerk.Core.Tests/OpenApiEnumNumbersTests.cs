// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Tests.ApiAnswers;
using Blocwerk.Web;
using Microsoft.OpenApi;

namespace Blocwerk.Core.Tests;

/// <summary>An enum that is a name in one field and a number in another is described as both, each under its own schema.</summary>
public sealed class OpenApiEnumNumbersTests
{
    private const string SchemaName = "x-schema-id";

    [Fact]
    public void TheEnumsTakenByName_AreFound_AndTheOthersAreLeftOut()
    {
        foreach (var type in new[] { typeof(LookOverFindingKind), typeof(LookOverAnswer), typeof(SplatQuality), typeof(HoldCategory) })
        {
            Assert.Contains(type, OpenApiEnumNumbers.NamedByField);
        }

        // A number everywhere, and a name everywhere.
        Assert.DoesNotContain(typeof(WallCaptureStatus), OpenApiEnumNumbers.NamedByField);
        Assert.DoesNotContain(typeof(HoldProposalStatus), OpenApiEnumNumbers.NamedByField);
    }

    [Theory]
    [InlineData(typeof(LookOverAnswer), false, "LookOverAnswerNumber")]
    [InlineData(typeof(LookOverAnswer?), false, "LookOverAnswerNumber")]
    [InlineData(typeof(LookOverAnswer), true, "Before")]
    [InlineData(typeof(WallCaptureStatus), false, "Before")]
    public void OnlyTheNumber_OfAnEnumTakenByName_GetsANameOfItsOwn(Type type, bool names, string expected)
    {
        var schema = new OpenApiSchema { Metadata = new Dictionary<string, object> { [SchemaName] = "Before" } };
        if (names)
        {
            schema.Enum = [JsonValue.Create("Settle")!];
        }

        OpenApiEnumNumbers.Separate(schema, type);

        Assert.Equal(expected, schema.Metadata[SchemaName]);
    }

    /// <summary>The description as checked in: a schema of an enum taken by name lists the names, never a bare number.</summary>
    [Fact]
    public void TheDescription_HasNoNumber_UnderTheNameOfAnEnumTakenByName()
    {
        var numbers = OpenApiEnumNumbers.NamedByField.Select(t => t.Name)
            .Where(n => ApiDocument.Schemas[n] is { } schema && schema["enum"] is null)
            .ToList();

        Assert.Empty(numbers);
    }
}
