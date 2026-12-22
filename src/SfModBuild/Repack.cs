// sf-mod-build repack <zip> --set <name in zip>=<file> [--set ...] --out <new zip>: replaces only text entries (.md and
// .txt, such as README and FEATURES) in a zip that already passed its tests, so its text can change without a rebuild.
// Every other entry is copied with the same name, order, time, attributes and contents (stored entries stay stored;
// the rest are deflated as zip does), then the new zip is read back and every entry is compared with the old one by
// SHA-256. The input is never changed. Refused: any entry that isn't .md or .txt, a replacement file that isn't text
// (a NUL byte or not UTF-8), a name the zip doesn't have, and an input zip with an unsafe name (absolute, a drive,
// "..", a backslash), a link, two entries with one name, or an archive that isn't whole.
// Exit 0 when the new zip was written and proved, 1 when writing or the proof failed (nothing is left at --out),
// 2 bad input (a missing option, a refused entry, a zip that can't be read).
using System.IO.Compression;
using System.Security.Cryptography;

namespace SfModBuild;

internal static class Repack
{
    public const string Usage =
        "usage: sf-mod-build repack <zip> --set <name in zip>=<file> [--set <name in zip>=<file>]... --out <new zip> [--verbose] [--log <file>]\n" +
        "  writes a copy of a zip that passed its tests with only its text entries (.md and .txt, such as README and FEATURES)\n" +
        "  replaced by your files, so the text can change without a rebuild; the plugin, archives and every other entry are\n" +
        "  copied with the same name, order, time and bytes, and the new zip is read back to prove it (SHA-256 per entry)\n" +
        "  --set      the entry to replace, its name as it is in the zip, = and your file, for example\n" +
        "             --set README-MyMod.md=README.md (give --set once per entry; only names already in the zip)\n" +
        "  --out      the new zip (never the input zip); <new zip>.files.sha256 goes beside it, as zip writes one\n" +
        "  refused: a plugin, an archive or any entry that isn't .md or .txt, a file that isn't text, and an input zip with\n" +
        "  an unsafe name (absolute, \"..\", a backslash), a link, two entries with one name, or an archive that is cut short\n" +
        "  exit codes: 0 written and proved, 1 writing or the proof failed (nothing is left at --out), 2 bad input";

    public static readonly ArgSpec Spec = new(new[] { "--set", "--out" }, Array.Empty<string>(), MaxPositionals: 1, Repeatable: new[] { "--set" });

    /// <summary>The entry endings repack may replace.</summary>
    static readonly string[] TextEndings = { ".md", ".txt" };

    public static bool IsTextName(string name) => TextEndings.Any(x => name.EndsWith(x, StringComparison.OrdinalIgnoreCase));

    /// <summary>Why an entry name could write outside the folder it is unpacked into, else null.</summary>
    public static string? UnsafeName(string name)
    {
        if (name.Length == 0) return "an empty name";
        if (name.Contains('\\')) return "a backslash";
        if (name.StartsWith('/')) return "an absolute path";
        if (name.Contains(':')) return "a drive or a colon";
        if (name.Any(char.IsControl)) return "a control character";
        if (name.Split('/').Any(s => s == "..")) return "\"..\"";
        return null;
    }

    /// <summary>True when the entry's attributes say it is a link: a Unix symlink mode, or a Windows reparse point.</summary>
    public static bool IsLink(ZipArchiveEntry e)
    {
        var a = unchecked((uint)e.ExternalAttributes);
        return ((a >> 16) & 0xF000) == 0xA000 || (a & 0x400) != 0;
    }

    /// <summary>True when the bytes are text: no NUL byte and valid UTF-8 (a BOM is fine).</summary>
    public static bool IsText(byte[] data)
    {
        if (Array.IndexOf(data, (byte)0) >= 0) return false;
        try
        {
            _ = new System.Text.UTF8Encoding(false, true).GetString(data);
            return true;
        }
        catch (System.Text.DecoderFallbackException) { return false; }
    }

    static int Cannot(TextWriter stdout, string why)
    {
        stdout.WriteLine($"RESULT: CANNOT REPACK ({why}).");
        return ExitCodes.BadInput;
    }

    public static int Run(ParsedArgs p, TextWriter stdout)
    {
        if (p.Positionals.Count == 0 || p.GetAll("--set").Count == 0 || p.Get("--out") is not { } outOption)
            return Cannot(stdout, "give the zip, at least one --set and --out. Fix: sf-mod-build repack <zip> --set <name in zip>=<file> --out <new zip>");
        var input = Path.GetFullPath(p.Positionals[0]);
        var output = Path.GetFullPath(outOption);
        if (!File.Exists(input)) return Cannot(stdout, $"{input} isn't a file. Fix: give the zip's path");
        if (string.Equals(input, output, StringComparison.OrdinalIgnoreCase))
            return Cannot(stdout, $"--out is the input zip, and repack never changes the zip that passed. Fix: give another path after --out");
        if (!output.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return Cannot(stdout, $"--out {output} doesn't end in .zip. Fix: give the new zip's path");
        if (Directory.Exists(output)) return Cannot(stdout, $"--out {output} is a folder. Fix: give the new zip's path, such as {Path.Combine(output, Path.GetFileName(input))}");
        if (File.Exists(output) && new FileInfo(output).LinkTarget != null) return Cannot(stdout, $"--out {output} is a link. Fix: give a plain path");

        // --set name=file, split at the first '=' (an entry name ends in .md or .txt, so it has no '=' worth keeping)
        var sets = new List<(string Name, string File)>();
        foreach (var s in p.GetAll("--set"))
        {
            var eq = s.IndexOf('=');
            if (eq <= 0 || eq == s.Length - 1)
                return Cannot(stdout, $"--set \"{Common.OneLine(s)}\" isn't <name in zip>=<file>. Fix: for example --set README-MyMod.md=README.md");
            var name = s[..eq];
            var file = Path.GetFullPath(s[(eq + 1)..]);
            if (!IsTextName(name))
                return Cannot(stdout, $"\"{Common.OneLine(name)}\" isn't a text entry: repack replaces only text entries (.md and .txt, such as README and FEATURES), never a plugin, an archive or a script. Fix: rebuild the mod to change anything else");
            if (sets.Any(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)))
                return Cannot(stdout, $"--set names \"{Common.OneLine(name)}\" twice. Fix: give each entry once");
            if (!File.Exists(file)) return Cannot(stdout, $"{file} (for {Common.OneLine(name)}) isn't a file. Fix: give the new text's path after the =");
            sets.Add((name, file));
        }

        Log.Write($"repack: {input} -> {output}, replacing {string.Join(", ", sets.Select(x => $"{x.Name} <- {x.File}"))}");
        var temp = output + Zip.PartialSuffix;
        try
        {
            using var zin = ZipFile.OpenRead(input);
            var entries = zin.Entries.ToList();
            // the input's own names: nothing unsafe, no link, no name twice (Windows treats letter case as the same file)
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in entries)
            {
                if (UnsafeName(e.FullName) is { } bad)
                    return Cannot(stdout, $"{Path.GetFileName(input)} has an entry with an unsafe name, \"{Common.OneLine(e.FullName)}\" ({bad}), that could unpack outside the mod's folder. Fix: rebuild the zip with sf-mod-build zip");
                if (IsLink(e))
                    return Cannot(stdout, $"{Path.GetFileName(input)} has an entry that is a link, \"{Common.OneLine(e.FullName)}\". Fix: rebuild the zip with sf-mod-build zip");
                if (!seen.Add(e.FullName))
                    return Cannot(stdout, $"{Path.GetFileName(input)} holds \"{Common.OneLine(e.FullName)}\" twice (letter case aside). Fix: rebuild the zip with sf-mod-build zip");
            }
            // each --set names an entry that is there, in its own spelling, and its new text is text
            var replace = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var (name, file) in sets)
            {
                var match = entries.FirstOrDefault(e => string.Equals(e.FullName, name, StringComparison.OrdinalIgnoreCase));
                if (match == null || match.Name.Length == 0)
                    return Cannot(stdout, $"{Path.GetFileName(input)} has no entry \"{Common.OneLine(name)}\", and repack only replaces entries it has. Fix: give the name as the zip has it (its text entries: {string.Join(", ", entries.Where(e => e.Name.Length > 0 && IsTextName(e.FullName)).Select(e => Common.OneLine(e.FullName)).DefaultIfEmpty("none"))})");
                var data = File.ReadAllBytes(file);
                if (!IsText(data))
                    return Cannot(stdout, $"{file} isn't text (it has a NUL byte or isn't UTF-8), and {Common.OneLine(match.FullName)} is a text entry. Fix: give the README or FEATURES file itself");
                replace[match.FullName] = data;
            }

            // the text is new, but the archives ship as they are: a cut-short one would go up again
            foreach (var e in entries.Where(e => e.FullName.EndsWith(".ba2", StringComparison.OrdinalIgnoreCase)))
            {
                using var s = e.Open();
                if (!Common.WholeArchive(s))
                    return Cannot(stdout, $"\"{Common.OneLine(e.FullName)}\" in {Path.GetFileName(input)} {Common.NotWhole}. Fix: run sf-mod-build pack again, then sf-mod-build zip, and test the new zip");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            if (File.Exists(temp)) File.Delete(temp);
            var sums = new System.Text.StringBuilder();
            using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite))
            using (var zout = new ZipArchive(fs, ZipArchiveMode.Create))
                foreach (var e in entries)
                {
                    // a stored entry (an archive, say) stays stored; the rest are deflated as zip does
                    var level = e.CompressedLength == e.Length ? CompressionLevel.NoCompression : CompressionLevel.Optimal;
                    var n = zout.CreateEntry(e.FullName, level);
                    n.LastWriteTime = e.LastWriteTime;
                    n.ExternalAttributes = e.ExternalAttributes;
                    using var to = n.Open();
                    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    if (replace.TryGetValue(e.FullName, out var data))
                    {
                        to.Write(data);
                        hash.AppendData(data);
                        Log.Write($"repack: {e.FullName} replaced ({data.Length} bytes)");
                    }
                    else
                    {
                        using var from = e.Open();
                        var buffer = new byte[81920];
                        int r;
                        while ((r = from.Read(buffer, 0, buffer.Length)) > 0) { hash.AppendData(buffer, 0, r); to.Write(buffer, 0, r); }
                    }
                    var sha = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
                    if (e.Name.Length > 0) sums.Append(sha).Append("  ").Append(e.FullName).Append('\n');
                }

            // the proof: read the new zip back and compare every entry with the old zip (or with the new text)
            var problem = Prove(entries, temp, replace, out var same);
            if (problem != null)
            {
                File.Delete(temp);
                stdout.WriteLine($"RESULT: FAILED, the new zip didn't match ({problem}); nothing was written at {output}. Fix: run again with --log and look at the log");
                return ExitCodes.Failed;
            }
            var sumFile = output + Zip.SumsSuffix;
            File.WriteAllText(sumFile + Zip.PartialSuffix, sums.ToString(), new System.Text.UTF8Encoding(false));
            File.Move(temp, output, overwrite: true);
            File.Move(sumFile + Zip.PartialSuffix, sumFile, overwrite: true);
            foreach (var name in replace.Keys) stdout.WriteLine($"replaced {Common.OneLine(name)}");
            stdout.WriteLine($"sha256   {Zip.Sha256(output)}");
            stdout.WriteLine($"files    {Path.GetFileName(sumFile)}");
            var k = replace.Count;
            stdout.WriteLine($"RESULT: OK, {k} text {(k == 1 ? "entry" : "entries")} replaced, {same} {(same == 1 ? "entry" : "entries")} byte-identical ({output})");
            return ExitCodes.Ok;
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Log.Write($"repack: {e}");
            try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception) { /* best effort */ }
            try { if (File.Exists(output + Zip.SumsSuffix + Zip.PartialSuffix)) File.Delete(output + Zip.SumsSuffix + Zip.PartialSuffix); } catch (Exception) { /* best effort */ }
            if (e is InvalidDataException) return Cannot(stdout, $"{input} can't be read as a zip ({e.Message}). Fix: give a whole zip");
            stdout.WriteLine($"RESULT: FAILED, {output} wasn't written ({e.Message}). Fix: close any program that has the zip open and run again");
            return ExitCodes.Failed;
        }
    }

    /// <summary>Compares the new zip with the old entries: same names in the same order, same times, and each entry's
    /// SHA-256 the old one's (or the new text's). The reason when anything differs, else null; same counts the entries
    /// that are byte-identical.</summary>
    static string? Prove(List<ZipArchiveEntry> old, string newZip, Dictionary<string, byte[]> replace, out int same)
    {
        same = 0;
        using var z = ZipFile.OpenRead(newZip);
        var fresh = z.Entries.ToList();
        if (fresh.Count != old.Count) return $"{fresh.Count} entries, the old zip has {old.Count}";
        for (var i = 0; i < old.Count; i++)
        {
            var a = old[i];
            var b = fresh[i];
            if (a.FullName != b.FullName) return $"entry {i + 1} is {Common.OneLine(b.FullName)}, the old zip has {Common.OneLine(a.FullName)}";
            if (a.LastWriteTime != b.LastWriteTime) return $"{Common.OneLine(a.FullName)} has another time";
            var want = replace.TryGetValue(a.FullName, out var data) ? Convert.ToHexString(SHA256.HashData(data)) : Hash(a);
            var got = Hash(b);
            Log.Write($"repack: {a.FullName}: {want} wanted, {got} written");
            if (want != got) return $"{Common.OneLine(a.FullName)} has other bytes";
            if (data == null) same++;
        }
        return null;
    }

    static string Hash(ZipArchiveEntry e)
    {
        using var s = e.Open();
        return Convert.ToHexString(SHA256.HashData(s));
    }
}
