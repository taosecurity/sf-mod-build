// sf-mod-build public-copy [sfmod.json] --to <folder> [--write]: makes and updates a mod's public copy (the folder you
// publish) from its private project: the files sfmod.json's "publicCopy" section shares, and no others. A dry run unless
// --write. A file in the public folder that the section doesn't name, or a word from the words file in any shared file or
// its name, is a PROBLEM, and then nothing is written. It never deletes, never runs git and never publishes. The write is
// all or nothing: when one file can't be written, the ones before it are put back.
// Exit 0 copied (or would copy, or nothing to do), 1 a problem stopped it, 2 it can't run.
using System.Text;
using System.Text.RegularExpressions;

namespace SfModBuild;

internal static class PublicCopy
{
    public const string Usage =
        "usage: sf-mod-build public-copy [<sfmod.json or its folder>] --to <public folder> [--write] [--verbose] [--log <file>]\n" +
        "  copies the files your mod shares from its private project to another folder, the one you publish, and shows\n" +
        "  where the two differ. sfmod.json's \"publicCopy\" section says what is shared:\n" +
        "    \"publicCopy\": {\n" +
        "      \"files\": [\"README.md\", \"LICENSE\", \"sfmod.json\", \"Scripts/Source\"],\n" +
        "      \"leaveOut\": [\"Scripts/Source/MYM/MyDraftScript.psc\"],\n" +
        "      \"own\": [\".gitignore\", \"AGENTS.md\"],\n" +
        "      \"ignored\": [\"release\"],\n" +
        "      \"words\": \"private-words.txt\"\n" +
        "    }\n" +
        "  files      the files and folders to share. In a folder, names that start with \".\", bin, obj, node_modules, dist,\n" +
        "             Thumbs.db and desktop.ini are left out; name one here to share it\n" +
        "  leaveOut   files and folders inside those that stay private\n" +
        "  own        files and folders the public folder has of its own (or its own version of): never written, but\n" +
        "             searched for the words\n" +
        "  ignored    files and folders there that you don't publish, such as build output git ignores: never looked at\n" +
        "  words      a UTF-8 text file with one private word, name or path per line. A # at the start of a line or after a\n" +
        "             space starts a comment. A word in a file or its name stops the copy. Capital letters don't matter, a\n" +
        "             word is found inside longer ones too, / or \\ in it finds both, and a space in it also finds a line\n" +
        "             end. Inside a zip, .ba2 or picture only plain text is found. A word can be missed where it is written\n" +
        "             another way: a letter as an escape (\\u00fc in a JSON file) or as a letter and a separate accent, a\n" +
        "             comment mark or formatting inside it, or a file that mixes UTF-16 with another encoding. So read the\n" +
        "             changes before you publish them\n" +
        "  --to       the public folder; it is made when it isn't there\n" +
        "  without --write nothing is written: it lists what is new and what changed\n" +
        "  anything else in the public folder stops it, so a file you no longer share is named until you delete it there\n" +
        "  files are taken as they are on disk, uncommitted changes too; a line-ending difference isn't a change\n" +
        "  it deletes nothing, runs no git and publishes nothing; those steps are yours\n" +
        "  exit codes: 0 copied (or would copy, or both match), 1 a problem stopped it (nothing written), 2 it couldn't run";

    public static readonly ArgSpec Spec = new(new[] { "--to" }, new[] { "--write" }, MaxPositionals: 1,
        Texts: new Dictionary<string, (string, string)> { ["--to"] = ("the public folder", "../MyMod-public") });

    /// <summary>GitHub refuses a bigger file.</summary>
    const long MaxBytes = 100L * 1024 * 1024;
    /// <summary>A Windows program without long path support opens a path of up to 259 characters.</summary>
    const int WindowsPath = 259, LongPath = 160;
    static readonly EnumerationOptions All = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    /// <summary>One word of the words file, as a search in text and in the bytes of a file that isn't UTF-8 or UTF-16 text
    /// (read as one character for each byte).</summary>
    sealed record Word(string Text, Regex InText, Regex InBytes);
    /// <summary>The ways a word may stand in such bytes. Windows-1252 gives no bytes for a letter it doesn't have.</summary>
    static readonly Encoding[] InFiles = { Encoding.UTF8, Encoding.Unicode,
        CodePagesEncodingProvider.Instance.GetEncoding(1252, new EncoderReplacementFallback(""), DecoderFallback.ReplacementFallback)! };

    /// <summary>A file to write: what is there now (null when it is new) and what goes there. A new file takes the
    /// permissions of From (null when it isn't a copy). art uses it too.</summary>
    internal sealed record Change(string Relative, string? From, string To, byte[]? Old, byte[] New);

    public static int Run(ParsedArgs p, TextWriter stdout)
    {
        if (p.Get("--to") is not { } to) return Cannot(stdout, "the public folder is missing. Fix: add --to <folder>, for example --to ../MyMod-public");
        var project = Common.LoadProject(p, stdout, "CANNOT COPY");
        if (project == null) return ExitCodes.BadInput;
        if (project.PublicCopy is not { } share)
            return Cannot(stdout, $"{project.File} has no \"publicCopy\" section. Fix: add \"publicCopy\": {{ \"files\": [\"README.md\", \"LICENSE\"] }} (sf-mod-build public-copy --help shows a full one)");
        var (mine, target) = (Common.Full(project.Folder), Common.Full(to));
        if (File.Exists(target)) return Cannot(stdout, $"--to {target} is a file. Fix: give a folder");
        if (Common.Same(target, mine) || Common.Under(target, mine) || Common.Under(mine, target))
            return Cannot(stdout, $"--to {target} is, holds or is inside the project's folder {mine}. Fix: give a folder beside it, for example --to ../{Path.GetFileName(mine)}-public");
        try { return Copy(share, mine, target, p.Has("--write"), stdout); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"public-copy: {e}");
            return Cannot(stdout, $"{e.Message.TrimEnd('.')}; nothing was written. Fix: close any program that holds the file, or check that you may read it, then run again");
        }
    }

    static int Cannot(TextWriter stdout, string why)
    {
        stdout.WriteLine($"RESULT: CANNOT COPY ({Common.OneLine(why)})");
        return ExitCodes.BadInput;
    }

    static string Count(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";
    static string Shown(string relative) => Common.OneLine(relative.Replace('\\', '/'));
    static bool In(string relative, IEnumerable<string> entries) => entries.Any(e => Common.Same(relative, e) || Common.Under(relative, e));

    static int Copy(SfModProject.ShareList share, string mine, string target, bool write, TextWriter stdout)
    {
        var words = new List<Word>();
        if (share.Words == null) stdout.WriteLine("note     sfmod.json has no publicCopy.words, so no file is searched for private words");
        else if (!File.Exists(share.Words)) return Cannot(stdout, $"there is no words file {share.Words} (publicCopy.words). Fix: write it, one word per line, or correct its name");
        else if (ReadWords(share.Words) is not { } read) return Cannot(stdout, $"{share.Words} (publicCopy.words) isn't UTF-8 text, so a word in it could be missed. Fix: save it as UTF-8");
        else if ((words = read).Count == 0) return Cannot(stdout, $"{share.Words} (publicCopy.words) holds no word. Fix: write one word per line, or leave publicCopy.words out");

        stdout.WriteLine($"public-copy: {Common.OneLine(mine)}");
        stdout.WriteLine($"  to: {Common.OneLine(target)}");
        if (!write) stdout.WriteLine("  dry run: nothing is written (add --write to copy the files)");

        var problems = new List<string>();
        var files = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in share.Files)
        {
            var path = Path.Combine(mine, entry);
            if (Link(mine, path) is { } link) problems.Add($"{Shown(entry)} {link}. Fix: put the files themselves there");
            else if (File.Exists(path)) files[entry] = path;
            else if (Directory.Exists(path)) Collect(mine, path, share, files, stdout, problems);
            else problems.Add($"{Shown(entry)} (publicCopy.files) isn't there. Fix: correct its name in {SfModProject.FileName}, or take it out");
        }
        // a wrong name would let the file it means be shared
        foreach (var entry in share.LeaveOut)
            if (!Path.Exists(Path.Combine(mine, entry))) problems.Add($"{Shown(entry)} (publicCopy.leaveOut) isn't there. Fix: correct its name in {SfModProject.FileName}, or take it out");
        foreach (var (list, entries) in new[] { ("leaveOut", share.LeaveOut), ("own", share.Own), ("ignored", share.Ignored) })
            foreach (var rel in files.Keys.Where(r => In(r, entries)).ToList())
            {
                files.Remove(rel);
                stdout.WriteLine($"left out {Shown(rel)} (publicCopy.{list} covers it)");
            }

        var own = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(target)) LookInTarget(target, target, share, files, own, problems);
        foreach (var entry in share.Own)
            stdout.WriteLine(own.Keys.Any(o => In(o, new[] { entry })) ? $"own      {Shown(entry)}" : $"note     {Shown(entry)} (publicCopy.own) isn't in the public folder yet");

        var (changes, notText) = (new List<Change>(), 0);
        foreach (var (rel, path) in files)
        {
            if (share.Words != null && Common.Same(path, share.Words))
            {
                problems.Add($"{Shown(rel)} is the words file itself. Fix: add it to publicCopy.leaveOut, or keep it outside the folders you share");
                continue;
            }
            if (Read(rel, path, words, problems, ref notText) is not { } data) continue;
            var there = Path.Combine(target, rel);
            var old = File.Exists(there) ? File.ReadAllBytes(there) : null;
            if (old != null && SameText(old, data)) continue;
            changes.Add(new(rel, path, there, old, data));
            stdout.WriteLine($"{(old == null ? "new    " : "changed")}  {Shown(rel)}");
        }
        foreach (var (rel, path) in own) Read(rel, path, words, problems, ref notText, "the public folder's own ");
        if (notText > 0 && words.Count > 0) stdout.WriteLine($"note     {Count(notText, "file")} (such as pictures and archives) searched only for words stored as plain text");
        if (files.Keys.MaxBy(r => r.Length) is { } longest && longest.Length > LongPath)
            stdout.WriteLine($"WARNING  the longest path has {longest.Length} characters ({Shown(longest)}): many Windows programs stop at {WindowsPath}, so they can open it only when the public folder's own path has at most {WindowsPath - 1 - longest.Length}");
        foreach (var x in problems) stdout.WriteLine($"PROBLEM  {x}");

        if (problems.Count > 0)
        {
            stdout.WriteLine($"RESULT: NOT COPIED ({Count(problems.Count, "problem")}; nothing written). Fix each PROBLEM line, then run again");
            return ExitCodes.Failed;
        }
        var made = $"{Count(changes.Count, "file")} ({changes.Count(c => c.Old == null)} new, {changes.Count(c => c.Old != null)} changed)";
        if (changes.Count == 0) stdout.WriteLine($"RESULT: OK, nothing to copy: {Common.OneLine(target)} matches the {Count(files.Count, "file")} you share");
        else if (!write) stdout.WriteLine($"RESULT: OK, dry run: would copy {made}; {files.Count - changes.Count} already match. Run again with --write to copy them");
        else if (WriteAll(changes, "The public folder") is { } failed) return Cannot(stdout, failed);
        else stdout.WriteLine($"RESULT: OK, copied {made} to {Common.OneLine(target)}; {files.Count - changes.Count} already matched. Next: read the changes there, then commit and publish them yourself");
        return ExitCodes.Ok;
    }

    /// <summary>Why a path can't be trusted (it is, or goes through, a link), else null.</summary>
    static string? Link(string root, string path) =>
        new FileInfo(path).LinkTarget is { } to ? $"is a link to {Common.OneLine(to)}" : Common.LinkOnTheWay(root, path) is { } way ? Common.OneLine(way) : null;

    /// <summary>Every file in a shared folder, apart from what is left out: leaveOut, names that start with ".", build
    /// folders and Explorer's own files.</summary>
    static void Collect(string mine, string folder, SfModProject.ShareList share, SortedDictionary<string, string> files, TextWriter stdout, List<string> problems)
    {
        foreach (var e in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", All).OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
        {
            var rel = Path.GetRelativePath(mine, e.FullName);
            if (In(rel, share.LeaveOut)) { stdout.WriteLine($"left out {Shown(rel)} (publicCopy.leaveOut)"); continue; }
            if (share.Files.Any(f => Common.Same(f, rel))) continue;   // files names it, so it is taken there
            if (e.Name.StartsWith('.') || SfModProject.SkippedAssetNames.Contains(e.Name, StringComparer.OrdinalIgnoreCase) || (e is DirectoryInfo && Rename.SkippedFolders.Contains(e.Name)))
            {
                stdout.WriteLine($"left out {Shown(rel)} (name it in publicCopy.files to share it)");
                continue;
            }
            if (e.LinkTarget is { } to) problems.Add($"{Shown(rel)} is a link to {Common.OneLine(to)}. Fix: put the files themselves there, or add it to publicCopy.leaveOut");
            else if (e is DirectoryInfo) Collect(mine, e.FullName, share, files, stdout, problems);
            else files[rel] = e.FullName;
        }
    }

    /// <summary>Looks through the public folder: its own files go in <paramref name="own"/>, and everything that is
    /// neither shared, own nor ignored is a PROBLEM (a folder with nothing of those in it is named once).</summary>
    static void LookInTarget(string target, string folder, SfModProject.ShareList share, SortedDictionary<string, string> files, SortedDictionary<string, string> own, List<string> problems)
    {
        foreach (var e in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", All).OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
        {
            var rel = Path.GetRelativePath(target, e.FullName);
            if (Common.Same(rel, ".git") || In(rel, share.Ignored)) continue;
            if (e.LinkTarget is { } to)
            {
                problems.Add($"{Shown(rel)} in the public folder is a link to {Common.OneLine(to)}. Fix: put the files themselves there, or add it to publicCopy.ignored");
                continue;
            }
            var isOwn = In(rel, share.Own);
            if (e is not DirectoryInfo)
            {
                if (isOwn) own[rel] = e.FullName;
                else if (!files.ContainsKey(rel)) NotShared(Shown(rel));
                continue;
            }
            if (isOwn || files.Keys.Concat(share.Own).Concat(share.Ignored).Any(f => Common.Under(f, rel))) LookInTarget(target, e.FullName, share, files, own, problems);
            else if (Directory.EnumerateFiles(e.FullName, "*", new EnumerationOptions { AttributesToSkip = 0, RecurseSubdirectories = true }).Any()) NotShared(Shown(rel) + "/");
        }
        void NotShared(string name) =>
            problems.Add($"{name} is in the public folder, but publicCopy doesn't share it. Fix: delete it there if it shouldn't be public, or name it in publicCopy.files, own or ignored");
    }

    /// <summary>The words, or null when the file isn't UTF-8 text (or UTF-16 with a byte order mark).</summary>
    static List<Word>? ReadWords(string file)
    {
        var words = new List<Word>();
        string[] lines;
        try { lines = File.ReadAllLines(file, new UTF8Encoding(false, true)); }
        catch (DecoderFallbackException) { return null; }
        if (lines.Any(l => l.Contains('\0'))) return null;   // UTF-16 without its mark
        // a comment may follow a word, and a # inside a word is part of it
        foreach (var line in lines.Select(l => Regex.Replace(l, @"(^|\s)#.*", "").Trim()).Where(l => l.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var inBytes = InFiles.Select(e => Pattern(line, s => string.Concat(s.EnumerateRunes().Select(r => AnyCase(e, r)))));
            words.Add(new(line, new(Pattern(line, Regex.Escape), RegexOptions.CultureInvariant | RegexOptions.IgnoreCase), new(string.Join('|', inBytes), RegexOptions.CultureInvariant)));
        }
        return words;

        // C:\Mods also finds C:/Mods and the C:\\Mods of a JSON file, and a space also finds the line end of wrapped text
        static string Pattern(string word, Func<string, string> written)
        {
            string AnyOf(params string[] these) => $"(?:{string.Join('|', these.Select(written))})+";
            var (slash, space) = (AnyOf("\\", "/"), AnyOf(" ", "\t", "\r", "\n", "\u00A0"));
            return string.Join(slash, Regex.Split(word, @"[\\/]+").Select(part => string.Join(space, Regex.Split(part, @"\s+").Select(written))));
        }
        // a capital letter's bytes aren't its small letter's bytes with another case, so both are spelled out
        static string AnyCase(Encoding e, Rune r)
        {
            var forms = new[] { r, Rune.ToUpperInvariant(r), Rune.ToLowerInvariant(r) }.Distinct().Select(x => e.GetBytes(x.ToString()))
                .Where(b => b.Length > 0).Select(b => Regex.Escape(Encoding.Latin1.GetString(b))).ToList();
            return forms.Count == 0 ? "(?!)" : $"(?:{string.Join('|', forms)})";   // (?!) never matches
        }
    }

    /// <summary>A file's bytes, after a search of its name and content for the words; null when it is too big.</summary>
    static byte[]? Read(string rel, string path, List<Word> words, List<string> problems, ref int notText, string whose = "")
    {
        foreach (var w in words.Where(w => w.InText.IsMatch(rel))) problems.Add($"{whose}{Shown(rel)} has \"{Common.OneLine(w.Text)}\" (publicCopy.words) in its name. Fix: rename it, or don't share it");
        if (new FileInfo(path).Length > MaxBytes)
        {
            problems.Add($"{whose}{Shown(rel)} is over 100 MB, more than GitHub takes in a repo. Fix: attach it to a release instead, and don't share it here");
            return null;
        }
        var data = File.ReadAllBytes(path);
        var text = Retarget.Decode(data, out var utf8);
        if (text == null) notText++;
        var searched = words.Count == 0 ? "" : text ?? Encoding.Latin1.GetString(data);
        // text that isn't all UTF-8 was read as one character for each byte, and the word itself may still be UTF-8 in it
        var bytes = text == null || (!utf8 && text.Length == data.Length);
        foreach (var w in words)
        {
            var hits = (bytes ? w.InBytes : w.InText).Matches(searched);
            if (hits.Count == 0) continue;
            var line = text != null ? $":{searched.AsSpan(0, hits[0].Index).Count('\n') + 1}" : "";
            problems.Add($"{whose}{Shown(rel)}{line} has \"{Common.OneLine(w.Text)}\" (publicCopy.words){(hits.Count > 1 ? $", {hits.Count} times in the file" : "")}. Fix: take it out, or don't share the file");
        }
        return data;
    }

    /// <summary>True when the bytes match, or both are text that differs only in line endings (git may change them).</summary>
    static bool SameText(byte[] a, byte[] b)
    {
        if (a.AsSpan().SequenceEqual(b)) return true;
        if (a.AsSpan().IndexOf((byte)0) >= 0 || b.AsSpan().IndexOf((byte)0) >= 0) return false;
        static string Plain(byte[] x) => Encoding.Latin1.GetString(x).Replace("\r\n", "\n");
        return Plain(a) == Plain(b);
    }

    /// <summary>Writes every change, or none: when one fails, the ones before it are undone. Null when done, else why;
    /// <paramref name="folder"/> is what the message calls the place written to.</summary>
    internal static string? WriteAll(List<Change> changes, string folder)
    {
        const string temp = ".sfmb-copy.tmp";
        var done = new List<Change>();
        var folders = new List<string>();   // made here, the outer ones first
        foreach (var c in changes)
        {
            try
            {
                var missing = new Stack<string>();
                for (var d = Path.GetDirectoryName(c.To); d != null && !Directory.Exists(d); d = Path.GetDirectoryName(d)) missing.Push(d);
                foreach (var d in missing) { Directory.CreateDirectory(d); folders.Add(d); }
                if (c.Old != null)
                {
                    Rename.ReplaceFile(c.To, c.New, temp);
                    done.Add(c);
                    continue;
                }
                using (var fs = new FileStream(c.To, FileMode.CreateNew, FileAccess.Write))
                {
                    done.Add(c);   // from here on it is this run's file, so an undo deletes it
                    fs.Write(c.New);
                }
                if (c.From != null && !OperatingSystem.IsWindows()) File.SetUnixFileMode(c.To, File.GetUnixFileMode(c.From));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Write($"public-copy: {c.To}: {e}");
                var stuck = new List<string>();
                foreach (var d in done)
                    try { if (d.Old != null) Rename.ReplaceFile(d.To, d.Old, temp); else File.Delete(d.To); }
                    catch (Exception e2) when (e2 is IOException or UnauthorizedAccessException) { Log.Write($"public-copy: {d.To}: {e2}"); stuck.Add(Shown(d.Relative)); }
                foreach (var d in Enumerable.Reverse(folders))
                    try { Directory.Delete(d); } catch (Exception e2) when (e2 is IOException or UnauthorizedAccessException) { Log.Write($"public-copy: {d}: {e2.Message}"); }
                return $"{Shown(c.Relative)} couldn't be written: {e.Message} "
                    + (stuck.Count == 0 ? $"{folder} is as it was. Fix: close the program that holds the file, or clear its read-only mark, then run again"
                        : $"These files have the new text and couldn't be put back: {string.Join(", ", stuck)}. Fix: restore them from git or your copy, then run again");
            }
        }
        return null;
    }
}
