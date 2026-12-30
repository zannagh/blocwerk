// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;
using Blocwerk.Core.Configuration;
using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Tests;

/// <summary>Which of the places that name the detector's model file wins.</summary>
public class HoldDetectionModelPathSettingTests
{
    private const string LongName = "BLOCWERK__HOLDDETECTION__MODELPATH";
    private const string ShortName = "HOLDDETECTION__MODELPATH";

    [Fact]
    public void TheFullName_WinsOverAppsettingsAndTheShortName()
    {
        var longBefore = Environment.GetEnvironmentVariable(LongName);
        var shortBefore = Environment.GetEnvironmentVariable(ShortName);
        try
        {
            Environment.SetEnvironmentVariable(LongName, "models/from-full-name.onnx");
            Environment.SetEnvironmentVariable(ShortName, "models/from-short-name.onnx");

            Assert.Equal("models/from-full-name.onnx", ModelPathWithFile());

            Environment.SetEnvironmentVariable(LongName, null);

            Assert.Equal("models/from-file.onnx", ModelPathWithFile());
        }
        finally
        {
            Environment.SetEnvironmentVariable(LongName, longBefore);
            Environment.SetEnvironmentVariable(ShortName, shortBefore);
        }
    }

    /// <summary>The app's order of sources: appsettings.json first, then the environment.</summary>
    private static string ModelPathWithFile()
    {
        var file = """{ "Blocwerk": { "HoldDetection": { "ModelPath": "models/from-file.onnx" } } }""";
        var configuration = new ConfigurationBuilder()
            .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(file)))
            .AddEnvironmentVariables()
            .Build();

        return new BlocwerkSettings(configuration).HoldDetection.ModelPath;
    }
}
