// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// A scan job's files kept in the scan's folder (<c>derived/</c>): a copy of its <c>job.json</c> (the bundle in the capture
/// store may go with the queue's clean-up, the job's choices must stay for a result uploaded later; only this copy says who
/// started the job and which uploaded photos its numbered ones are), and the folder a result
/// is unpacked into while it is checked or imported.
/// </summary>
public sealed class ScanJobFiles(ICaptureFileStore files)
{
    private readonly ScanStorage storage = new(files);

    /// <summary>Keeps <paramref name="job"/>'s <c>job.json</c> with its scan.</summary>
    public void Keep(ScanJobDocument job)
    {
        var path = JobPath(job.ScanId, job.JobId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, job.ToJson());
    }

    /// <summary>The job's <c>job.json</c>: the kept copy, else the bundle's; <see cref="InvalidDataException"/> when neither is there.</summary>
    public ScanJobDocument Read(GpuJob job)
    {
        var path = JobPath(job.CaptureId, job.Id);
        return File.Exists(path) ? ScanJobDocument.Parse(File.ReadAllText(path)) : ScanJobBundle.Read(files, job.BundlePath);
    }

    /// <summary>
    /// Whether the job is from before the numbered photo names: its kept copy names the photos as uploaded, so its runner
    /// must be given the files under those names. Any other job, one without a readable copy included, has numbered ones.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <returns>True for such an old job.</returns>
    public bool HasUploadedNames(GpuJob job)
    {
        try
        {
            var path = JobPath(job.CaptureId, job.Id);
            return File.Exists(path) && ScanJobDocument.Parse(File.ReadAllText(path)).Photos.Any(p => p.Original is null);
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>Records the update run the import of <paramref name="jobId"/>'s result opened.</summary>
    public void RecordRun(Guid scanId, Guid jobId, Guid refreshId)
    {
        var path = RunPath(scanId, jobId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, refreshId.ToString());
    }

    /// <summary>The update run the import of the job's result opened, when recorded (imports since this record exist).</summary>
    public Guid? RecordedRun(Guid scanId, Guid jobId) =>
        File.Exists(RunPath(scanId, jobId)) && Guid.TryParse(File.ReadAllText(RunPath(scanId, jobId)), out var id) ? id : null;

    /// <summary>Records that the admins were told the job's result proposed the wall's first model.</summary>
    public void RecordProposalNotified(Guid scanId, Guid jobId)
    {
        var path = NotifiedPath(scanId, jobId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, string.Empty);
    }

    /// <summary>Whether the admins were already told this job's proposal (a retried import after a failed one must not tell them again).</summary>
    public bool ProposalNotified(Guid scanId, Guid jobId) => File.Exists(NotifiedPath(scanId, jobId));

    /// <summary>
    /// Records that a person is asked about the job's model, and why; also when nobody could be told, unlike
    /// <see cref="RecordProposalNotified"/>.
    /// </summary>
    public void RecordAsked(Guid scanId, Guid jobId, IEnumerable<ScanAskReason> reasons)
    {
        var path = AskedPath(scanId, jobId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path, reasons.Select(r => r.ToString()));
    }

    /// <summary>Why a person was asked about the job's model; null when nobody was, or it is not written down.</summary>
    public IReadOnlyList<ScanAskReason>? AskedBecause(Guid scanId, Guid jobId) => File.Exists(AskedPath(scanId, jobId))
        ? [.. File.ReadAllLines(AskedPath(scanId, jobId)).Where(l => Enum.TryParse<ScanAskReason>(l, out _)).Select(Enum.Parse<ScanAskReason>)]
        : null;

    /// <summary>What starting the wall again needs: <see cref="RecordAngles"/> and <see cref="RecordSegments"/>.</summary>
    public void RecordForStartingAgain(Guid scanId, Guid jobId, int before, int confirmed, IReadOnlyCollection<Guid> segments)
    {
        RecordAngles(scanId, jobId, before, confirmed);
        RecordSegments(scanId, jobId, segments);
    }

    /// <summary>Records the wall's angle before the job's model was confirmed and the one it got, so starting again brings it back.</summary>
    public void RecordAngles(Guid scanId, Guid jobId, int before, int confirmed)
    {
        var path = AnglePath(scanId, jobId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $"{before} {confirmed}");
    }

    /// <summary>The recorded angles; null for a model confirmed before they were recorded.</summary>
    public (int Before, int Confirmed)? RecordedAngles(Guid scanId, Guid jobId)
    {
        var path = AnglePath(scanId, jobId);
        var parts = File.Exists(path) ? File.ReadAllText(path).Split(' ') : [];
        return parts.Length == 2 && int.TryParse(parts[0], out var before) && int.TryParse(parts[1], out var confirmed) ? (before, confirmed) : null;
    }

    /// <summary>Records the segments the confirmed model made, so starting again takes back those and no other.</summary>
    public void RecordSegments(Guid scanId, Guid jobId, IReadOnlyCollection<Guid> segments)
    {
        var path = SegmentPath(scanId, jobId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path, segments.Select(id => id.ToString("N")));
    }

    /// <summary>The recorded segments; none for a model confirmed before they were recorded.</summary>
    public HashSet<Guid> RecordedSegments(Guid scanId, Guid jobId)
    {
        var path = SegmentPath(scanId, jobId);
        return File.Exists(path) ? [.. File.ReadAllLines(path).Where(l => Guid.TryParse(l, out _)).Select(Guid.Parse)] : [];
    }

    /// <summary>A new, unused folder in the scan's folder to unpack a result of <paramref name="jobId"/> into.</summary>
    public string UnpackFolder(Guid scanId, Guid jobId) =>
        Path.Combine(storage.Folder(scanId), "derived", "results", $"{jobId:N}-{Guid.NewGuid():N}");

    /// <summary>Deletes an unpack folder; a leftover goes with the scan.</summary>
    public static void Drop(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (IOException)
        {
            // Left in the scan's folder; removing the scan removes it.
        }
    }

    /// <summary>Unpacked results a crash or a busy file left behind. Only for a scan nothing imports now.</summary>
    public void DropLeftoverResults(Guid scanId) => Drop(Path.Combine(storage.Folder(scanId), "derived", "results"));

    private string RunPath(Guid scanId, Guid jobId) => Path.Combine(storage.Folder(scanId), "derived", "jobs", $"{jobId:N}.run");

    private string NotifiedPath(Guid scanId, Guid jobId) => Path.Combine(storage.Folder(scanId), "derived", "jobs", $"{jobId:N}.notified");

    private string AskedPath(Guid scanId, Guid jobId) => Path.Combine(storage.Folder(scanId), "derived", "jobs", $"{jobId:N}.asked");

    private string AnglePath(Guid scanId, Guid jobId) => Path.Combine(storage.Folder(scanId), "derived", "jobs", $"{jobId:N}.angles");

    private string SegmentPath(Guid scanId, Guid jobId) => Path.Combine(storage.Folder(scanId), "derived", "jobs", $"{jobId:N}.segments");

    private string JobPath(Guid scanId, Guid jobId) => Path.Combine(storage.Folder(scanId), "derived", "jobs", $"{jobId:N}.json");
}
