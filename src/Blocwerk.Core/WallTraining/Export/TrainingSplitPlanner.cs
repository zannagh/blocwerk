// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using System.Text;

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>
/// Splits by group, never by image: photos whose perceptual hashes (also mirrored) lie within 10 bits are one group, and a
/// group is wholly train (80 %), val (10 %) or test (10 %). A split once given is kept; when groups with different stored
/// splits join, test wins (so nothing seen in a test is ever trained on) and the report names the group.
/// </summary>
public static class TrainingSplitPlanner
{
    public const string Train = "train";
    public const string Val = "val";
    public const string Test = "test";

    public static TrainingSplitPlan Plan(IReadOnlyList<ExportPhoto> photos, IReadOnlyDictionary<Guid, string> stored)
    {
        var root = photos.ToDictionary(p => p.ProjectId, p => p.ProjectId);
        Guid Find(Guid id) => root[id] == id ? id : root[id] = Find(root[id]);
        for (var i = 0; i < photos.Count; i++)
        {
            for (var j = i + 1; j < photos.Count; j++)
            {
                var (a, b) = (photos[i], photos[j]);
                if (PerceptualHash.Similar(a.SimilarityHash, b.SimilarityHash, b.MirrorSimilarityHash))
                {
                    root[Find(a.ProjectId)] = Find(b.ProjectId);
                }
            }
        }

        var splits = new Dictionary<Guid, string>();
        var groups = new Dictionary<Guid, string>();
        var merged = new List<string>();
        foreach (var members in photos.GroupBy(p => Find(p.ProjectId)))
        {
            var key = members.Min(p => p.SimilarityHash).ToString("x16");
            var known = members.Select(p => stored.GetValueOrDefault(p.ProjectId)).OfType<string>().Distinct().ToList();
            if (known.Count > 1)
            {
                merged.Add(key);
            }

            var split = known.Contains(Test) ? Test : known.FirstOrDefault() ?? FromKey(key);
            foreach (var photo in members)
            {
                splits[photo.ProjectId] = split;
                groups[photo.ProjectId] = key;
            }
        }

        return new TrainingSplitPlan(splits, groups, merged);
    }

    /// <summary>A new group's split, decided by its key alone.</summary>
    public static string FromKey(string key)
    {
        var bucket = SHA256.HashData(Encoding.UTF8.GetBytes(key))[0] % 10;
        return bucket switch
        {
            8 => Val,
            9 => Test,
            _ => Train,
        };
    }
}
