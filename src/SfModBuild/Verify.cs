// sf-mod-build verify <zip> --against <zip, folder or Data folder>: compares the files in a zip with the files of
// another zip, of a folder, or of the game's Data folder, by SHA-256 of the contents. A file counts when the other side
// has a file of the same name (the zip's entry name, relative to the folder) with the same bytes. Nothing is written.
// Exit 0 when every file in the zip matches, 1 when any differs or is missing (each one is listed), 2 when it can't
// check (a missing option, a path that isn't there, a file that isn't a zip).
using System.IO.Compression;
using System.Security.Cryptography;

namespace SfModBuild;

internal static class Verify
{
    public const string Usage =
        "usage: sf-mod-build verify <zip> --against <zip, folder or game Data folder> [--verbose] [--log <file>]\n" +
        "  compares every file in the first zip with the file of the same name in another zip, in a folder, or in the game's Data folder, by SHA-256 of the contents\n" +
        "  prints one line per file (ok, DIFFERS or MISSING); extra files on the other side are not looked at\n" +
        "  exit codes: 0 every file matches, 1 a file differs or is missing, 2 it couldn't check (a path that isn't there, not a zip)";

    public static readonly ArgSpec Spec = new(new[] { "--against" }, Array.Empty<string>(), MaxPositionals: 1);

    public static int Run(ParsedArgs p, TextWriter stdout)
    {
        if (p.Positionals.Count == 0 || p.Get("--against") is not { } against)
        {
            stdout.WriteLine("RESULT: CANNOT VERIFY (give the zip and what to compare it with). Fix: sf-mod-build verify <zip> --against <zip, folder or Data folder>");
            return ExitCodes.BadInput;
        }
        var zipPath = Path.GetFullPath(p.Positionals[0]);
        if (!File.Exists(zipPath))
        {
            stdout.WriteLine($"RESULT: CANNOT VERIFY ({zipPath} isn't a file. Fix: give the zip's path)");
            return ExitCodes.BadInput;
        }
        var other = Path.GetFullPath(against);
        var otherIsFolder = Directory.Exists(other);
        if (!otherIsFolder && !File.Exists(other))
        {
            stdout.WriteLine($"RESULT: CANNOT VERIFY ({other} isn't there. Fix: give a zip, a folder or the game's Data folder after --against)");
            return ExitCodes.BadInput;
        }
        Log.Write($"verify: {zipPath} against {other} ({(otherIsFolder ? "a folder" : "a zip")})");
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            var files = zip.Entries.Where(e => e.Name.Length > 0).OrderBy(e => e.FullName, StringComparer.Ordinal).ToList();
            ZipArchive? otherZip = null;
            Dictionary<string, ZipArchiveEntry>? otherEntries = null;
            if (!otherIsFolder)
            {
                otherZip = ZipFile.OpenRead(other);
                otherEntries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in otherZip.Entries.Where(e => e.Name.Length > 0)) otherEntries.TryAdd(e.FullName, e);
            }
            using (otherZip)
            {
                int same = 0, differ = 0, missing = 0;
                foreach (var e in files)
                {
                    var mine = Hash(e);
                    string? theirs = null;
                    if (otherEntries != null)
                    {
                        if (otherEntries.TryGetValue(e.FullName, out var oe)) theirs = Hash(oe);
                    }
                    else
                    {
                        var file = Path.GetFullPath(Path.Combine(other, e.FullName));
                        // an entry name that climbs out of the folder (../x) never matches
                        if (file.StartsWith(other.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(file))
                        {
                            using var s = File.OpenRead(file);
                            theirs = Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant();
                        }
                    }
                    // a zip from someone else may name an entry with a line break or terminal codes
                    var shown = Common.OneLine(e.FullName);
                    Log.Write($"verify: {shown}: {mine} here, {theirs ?? "nothing"} there");
                    if (theirs == null) { missing++; stdout.WriteLine($"MISSING  {shown}"); }
                    else if (theirs != mine) { differ++; stdout.WriteLine($"DIFFERS  {shown}"); }
                    else { same++; stdout.WriteLine($"ok       {shown}"); }
                }
                if (differ + missing == 0)
                {
                    stdout.WriteLine($"RESULT: OK, all {same} files of {Path.GetFileName(zipPath)} match {other}");
                    return ExitCodes.Ok;
                }
                stdout.WriteLine($"RESULT: DIFFERENT, of {files.Count} files {same} match, {differ} differ and {missing} are missing in {other}");
                return ExitCodes.Failed;
            }
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Log.Write($"verify: {e}");
            stdout.WriteLine($"RESULT: CANNOT VERIFY ({e.Message} Fix: check that both paths are readable and the zips are whole)");
            return ExitCodes.BadInput;
        }
    }

    static string Hash(ZipArchiveEntry e)
    {
        using var s = e.Open();
        return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant();
    }
}
