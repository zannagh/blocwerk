// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Recognition.Pull;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Blocwerk.Web.Recognition;

/// <summary>
/// Runs the pull direction model in the app, on one processor thread: it works behind the pages and must not slow them down.
/// The file lies beside the detector's, in the models directory, and is taken only when it is exactly the one this app was
/// made for. Without it nothing is suggested, and one log line says so.
/// </summary>
public sealed class OnnxPullDirectionModel(RecognitionQueueOptions options, ILogger<OnnxPullDirectionModel> logger) : IPullDirectionModel, IDisposable
{
    /// <summary>The model's file name in the models directory.</summary>
    public const string FileName = "pull-direction-2026-12-30.onnx";

    private const string Sha256 = "1919f5140fb131ee0a814066c0f19a1bbedfe38909f7b26e4501b84f9069f009";
    private const int Planes = 4;
    private const int Side = 320;

    private readonly Lock gate = new();
    private InferenceSession? session;
    private bool looked;

    /// <inheritdoc/>
    public bool IsReady() => Session() is not null;

    /// <inheritdoc/>
    public IReadOnlyList<PullEstimate> Estimate(byte[] patches, int count)
    {
        // The lock is held while the model runs: an app that stops must not free it under a run, which would end the process
        // hard. Stopping waits for one group instead, about a second.
        lock (gate)
        {
            var model = Session() ?? throw new InvalidOperationException("The pull direction model is not there.");
            var input = new DenseTensor<byte>(patches.AsMemory(0, count * Planes * Side * Side), [count, Planes, Side, Side]);
            using var results = model.Run([NamedOnnxValue.CreateFromTensor("patch", input)]);
            var directions = results.First(r => r.Name == "direction").AsTensor<float>();
            var certainties = results.First(r => r.Name == "certainty").AsTensor<float>();
            return [.. Enumerable.Range(0, count).Select(i => new PullEstimate(directions[i, 0], directions[i, 1], certainties[i]))];
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (gate)
        {
            looked = true;
            session?.Dispose();
            session = null;
        }
    }

    private InferenceSession? Session()
    {
        lock (gate)
        {
            if (!looked)
            {
                looked = true;
                session = Load(Path.Combine(options.ModelsDirectory, FileName));
            }

            return session;
        }
    }

    private InferenceSession? Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                logger.LogInformation("No pull direction model at {Path}: no directions are suggested", path);
                return null;
            }

            var file = File.ReadAllBytes(path);
            if (Convert.ToHexStringLower(SHA256.HashData(file)) != Sha256)
            {
                logger.LogWarning("The pull direction model at {Path} is another file than expected: no directions are suggested", path);
                return null;
            }

            using var one = new Microsoft.ML.OnnxRuntime.SessionOptions { IntraOpNumThreads = 1, InterOpNumThreads = 1 };
            return new InferenceSession(file, one);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OnnxRuntimeException)
        {
            logger.LogWarning(ex, "The pull direction model at {Path} cannot be loaded: no directions are suggested", path);
            return null;
        }
    }
}
