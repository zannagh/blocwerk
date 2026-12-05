// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using System.Text;

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>
/// Splits by group, never by image, and a photo's split never changes once it was exported.
/// <list type="bullet">
/// <item>A photo exported before keeps its stored split.</item>
/// <item>New photos whose perceptual hashes (also mirrored) lie within 10 bits are one group, together with any stored
/// photo they resemble, from every earlier download, not only this one.</item>
/// <item>A group that resembles stored photos of one split takes that split; one that resembles stored photos of several
/// splits is left out (and named in the report), since any split would put near-copies on both sides.</item>
/// <item>Any other group is train (80 %), val (10 %) or test (10 %), decided by its key.</item>
/// </list>
/// </summary>
public static class TrainingSplitPlanner
{
    public const string Train = "train";
    public const string Val = "val";
    public const string Test = "test";

    public static TrainingSplitPlan Plan(IReadOnlyList<ExportPhoto> photos, IReadOnlyList<StoredSplit> stored)
    {
        var known = stored.ToDictionary(s => s.ProjectId);
        var fresh = photos.Where(p => !known.ContainsKey(p.ProjectId)).ToList();
        var splits = new Dictionary<Guid, string>();
        var groups = new Dictionary<Guid, string>();
        foreach (var photo in photos.Where(p => known.ContainsKey(p.ProjectId)))
        {
            splits[photo.ProjectId] = known[photo.ProjectId].Split;
            groups[photo.ProjectId] = known[photo.ProjectId].Group;
        }

        var leftOut = new List<Guid>();
        foreach (var members in Group(fresh))
        {
            var key = Key(members.Min(p => p.SimilarityHash));
            var near = members
                .SelectMany(p => stored.Where(s => Alike(p.SimilarityHash, p.MirrorSimilarityHash, s.SimilarityHash, s.MirrorSimilarityHash)))
                .Select(s => s.Split)
                .Distinct()
                .ToList();
            if (near.Count > 1)
            {
                leftOut.AddRange(members.Select(p => p.ProjectId));
                continue;
            }

            var split = near.SingleOrDefault() ?? FromKey(key);
            foreach (var photo in members)
            {
                splits[photo.ProjectId] = split;
                groups[photo.ProjectId] = key;
            }
        }

        return new TrainingSplitPlan(splits, groups, fresh.Select(p => p.ProjectId).Except(leftOut).ToHashSet(), leftOut);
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

    private static IEnumerable<List<ExportPhoto>> Group(List<ExportPhoto> photos)
    {
        var root = photos.ToDictionary(p => p.ProjectId, p => p.ProjectId);
        Guid Find(Guid id) => root[id] == id ? id : root[id] = Find(root[id]);
        for (var i = 0; i < photos.Count; i++)
        {
            for (var j = i + 1; j < photos.Count; j++)
            {
                var (a, b) = (photos[i], photos[j]);
                if (Alike(a.SimilarityHash, a.MirrorSimilarityHash, b.SimilarityHash, b.MirrorSimilarityHash))
                {
                    root[Find(a.ProjectId)] = Find(b.ProjectId);
                }
            }
        }

        return photos.GroupBy(p => Find(p.ProjectId)).Select(g => g.ToList());
    }

    // Either photo may be the mirrored one.
    private static bool Alike(long hash, long mirrored, long otherHash, long otherMirrored) =>
        PerceptualHash.Similar(hash, otherHash, otherMirrored) || PerceptualHash.Similar(otherHash, hash, mirrored);

    private static string Key(long hash) => hash.ToString("x16");
}
