// check.movedRefs (0.9.0): finds the older build a zip is compared with for moved persistent references, which
// sf-mod-check then reads with --moved-since. An older build is a zip in the same folder whose name is this zip's name
// with a lower version where the version is. A spike (the word spike in the zip's name, or check.movedRefs "spike")
// is compared with the newest older build of either kind: its own name, or its release twin (the name without the
// spike word, so MyMod-spike-0.3.0.zip looks at MyMod-spike-0.2.9.zip and MyMod-0.2.0.zip). A release is compared
// with the newest older release only, since that is what players' saves were made with. A part's zip has no spike
// word in its name, so it is compared with the same part's zip at the version of the main zip's older build.
using System.Text.RegularExpressions;

namespace SfModBuild;

internal static class MovedRefs
{
    static readonly Regex SpikeWord = new(@"(^|[-_. ])spike([-_. ]|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The zip's name minus the mod's name at its start, so a mod called Spike isn't a spike by its name alone.</summary>
    static (string Head, string Tail) Split(string fileName, string modName) =>
        modName.Length > 0 && fileName.StartsWith(modName, StringComparison.OrdinalIgnoreCase)
            ? (fileName[..modName.Length], fileName[modName.Length..])
            : ("", fileName);

    /// <summary>True when the zip's name (apart from the mod's name) has the word spike, set off by - _ . or a space.</summary>
    public static bool IsSpike(string fileName, string modName) => SpikeWord.IsMatch(Split(fileName, modName).Tail);

    /// <summary>The release twin of a spike zip's name: the spike word and one separator taken out
    /// (MyMod-spike-0.3.0.zip to MyMod-0.3.0.zip), or null when the name has no spike word.</summary>
    public static string? SpikeTwin(string fileName, string modName)
    {
        var (head, rest) = Split(fileName, modName);
        var inner = Regex.Match(rest, @"[-_. ]spike(?=[-_. ])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (inner.Success) return head + rest.Remove(inner.Index, inner.Length);
        var start = Regex.Match(rest, @"^spike[-_. ]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return start.Success ? head + rest[start.Length..] : null;
    }

    /// <summary>A pattern for the zip's name with any version where this version is (the last place it stands on its
    /// own), or null when the name doesn't hold the version.</summary>
    public static Regex? VersionPattern(string fileName, string version)
    {
        var all = Regex.Matches(fileName, @"(?<![0-9.])" + Regex.Escape(version) + @"(?![0-9]|\.[0-9])");
        if (all.Count == 0) return null;
        var m = all[^1];
        return new Regex("^" + Regex.Escape(fileName[..m.Index]) + @"([0-9]+(?:\.[0-9]+)*)" + Regex.Escape(fileName[(m.Index + m.Length)..]) + "$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    /// <summary>Compares two versions of numbers and dots by number (0.1.10 is after 0.1.9; 0.1 and 0.1.0 are equal).</summary>
    public static int CompareVersions(string a, string b)
    {
        var x = a.Split('.');
        var y = b.Split('.');
        for (var i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            var p = i < x.Length ? x[i].TrimStart('0') : "";
            var q = i < y.Length ? y[i].TrimStart('0') : "";
            var c = p.Length != q.Length ? p.Length.CompareTo(q.Length) : string.CompareOrdinal(p, q);
            if (c != 0) return Math.Sign(c);
        }
        return 0;
    }

    /// <summary>The older build to compare the zip with (full path), or null when there is none. Spike: the newest older
    /// zip of its own name or its release twin's (its own name first at the same version); release: of its own name.</summary>
    public static string? FindOlder(string zipPath, string version, bool spike, string modName)
    {
        var folder = Path.GetDirectoryName(zipPath);
        var file = Path.GetFileName(zipPath);
        var patterns = new List<Regex>();
        if (VersionPattern(file, version) is { } own) patterns.Add(own);
        if (spike && SpikeTwin(file, modName) is { } twin && VersionPattern(twin, version) is { } release) patterns.Add(release);
        if (patterns.Count == 0 || folder == null || !Directory.Exists(folder)) return null;

        string[] files;
        try { files = Directory.GetFiles(folder, "*.zip"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"check: couldn't list {folder} for an older build: {e.Message}");
            return null;
        }
        string? best = null, bestVersion = null;
        var bestKind = int.MaxValue;
        foreach (var f in files.Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(f);
            for (var k = 0; k < patterns.Count; k++)
            {
                var m = patterns[k].Match(name);
                if (!m.Success) continue;
                var v = m.Groups[1].Value;
                if (CompareVersions(v, version) < 0)
                {
                    var c = bestVersion == null ? 1 : CompareVersions(v, bestVersion);
                    if (c > 0 || (c == 0 && k < bestKind)) (best, bestVersion, bestKind) = (f, v, k);
                }
                break;
            }
        }
        Log.Write(best == null ? $"check: no older build of {file} in {folder}" : $"check: the older build of {file} is {best}");
        return best;
    }

    /// <summary>Where a part zip's older build would be: the same part zip at the version of the main zip's older build
    /// (a part zip's name has no spike word, so the main zip decides). Null when the name holds no version.</summary>
    public static string? PartAt(string partZip, string version, string olderVersion)
    {
        var file = Path.GetFileName(partZip);
        var all = Regex.Matches(file, @"(?<![0-9.])" + Regex.Escape(version) + @"(?![0-9]|\.[0-9])");
        if (all.Count == 0) return null;
        var m = all[^1];
        return Path.Combine(Path.GetDirectoryName(partZip) ?? "", file[..m.Index] + olderVersion + file[(m.Index + m.Length)..]);
    }

    /// <summary>The version in an older build's name that FindOlder matched (the main zip's name with another version).</summary>
    public static string? VersionOf(string olderZip, string zipPath, string version, bool spike, string modName)
    {
        var file = Path.GetFileName(zipPath);
        var name = Path.GetFileName(olderZip);
        var patterns = new[] { VersionPattern(file, version), spike && SpikeTwin(file, modName) is { } twin ? VersionPattern(twin, version) : null };
        return patterns.Select(p => p?.Match(name)).FirstOrDefault(m => m is { Success: true })?.Groups[1].Value;
    }

    /// <summary>How many moved-reference WARNING lines the checker printed (a reference that moved; not its counts or
    /// an older build it couldn't read).</summary>
    public static int CountMoved(string output) =>
        output.Split('\n').Select(l => l.TrimStart()).Count(l => l.StartsWith("WARNING", StringComparison.Ordinal)
            && l.Contains("[moved-ref]", StringComparison.Ordinal) && l.Contains(" moved since ", StringComparison.Ordinal));
}
