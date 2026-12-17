// sf-mod-build rename [folder] --from <old prefix> --to <new prefix> [--namespace <OLD>=<NEW>] [--exceptions <file>]
//   [--keep <name or prefix*>]... [--write]: renames a mod's own record names (an EditorID prefix such as MyMod_ to
// BejMM_) and, with --namespace, its Papyrus script namespace, in the project's source files: the builder's code, the
// .psc scripts (property names that match EditorIDs; a script named with the prefix gets its file renamed), ids.lock.json
// keys (so every FormID stays where it was), lists, scripts, project files (.csproj, .ppj) and sfmod.json (there only
// its namespaces lists for the whole-string namespace; elsewhere only inside a path call). A plugin's name stays
// wherever it stands, with a WARNING. Only scripts move, so another file or folder named with a renamed name, or a new
// name that already exists in any case, is a PROBLEM. A name is a whole
// word made of letters, digits and _ that starts with the old prefix; the
// names the mod's bej-exceptions.txt lists (one per line, "Name*" for a prefix, # for a comment) and each --keep keep
// theirs. The prefix alone ("MyMod_" + x, a name made in code) is renamed like any name, unless kept, and each place
// is listed with its line, since only the mod's author knows whether the names it makes are theirs or inherited.
// Without --write nothing is written: it shows what would change. Markdown files are never changed (they hold
// history); the report counts their mentions so they can be edited by hand. Built files (.esm, .esp, .esl, .pex) are
// never changed either: compile and build again after a rename.
// Exit 0 when it renamed (or would rename) without a problem, or found nothing to rename; 1 when a problem stopped it
// (a new name that already exists, a folder to move whose new name is taken, a file or folder named with an old
// name); 2 when it can't run (a wrong option).
using System.Text;
using System.Text.RegularExpressions;

namespace SfModBuild;

internal static class Rename
{
    public const string Usage =
        "usage: sf-mod-build rename [project folder] --from <old prefix> --to <new prefix> [--namespace <OLD>=<NEW>]\n" +
        "                           [--exceptions <file>] [--keep <name or prefix*>]... [--write] [--verbose] [--log <file>]\n" +
        "  renames the mod's own record names (EditorIDs that start with --from) to start with --to in the project's source\n" +
        "  files: the builder's code, .psc scripts (property names that match EditorIDs; a script named with the prefix gets\n" +
        "  its file renamed too), ids.lock.json keys (FormIDs stay), lists, build scripts, project files (.csproj, .ppj)\n" +
        "  and sfmod.json. A plugin's name (MyMod_Patch of MyMod_Patch.esm, in its archive's name and a ModKey too) stays,\n" +
        "  with a WARNING. Only scripts move: another file or folder named with a name it would change is a PROBLEM\n" +
        "  (rename it by hand first, or --keep it), and a name in a path is listed with its line. A new name that already\n" +
        "  exists, in any letter case, is a PROBLEM. --namespace renames the Papyrus\n" +
        "  script namespace too (OLD:Script; OLD/ and OLD\\ in paths, and OLD at the end of one, which is listed and left\n" +
        "  when a space follows it; the script folders named\n" +
        "  OLD in any letter case, sub-namespace folders included; and \"OLD\" as a whole string in sfmod.json's namespaces lists and in a\n" +
        "  path call: Path.Combine(scripts, \"OLD\", ...), Path.Join or os.path.join); each path and whole string outside\n" +
        "  the scripts and sfmod.json is listed with its line, since an asset folder named OLD isn't moved (when the\n" +
        "  project has a folder named OLD that holds no scripts, those are listed and left as they are), and \"OLD\"\n" +
        "  anywhere else (it may be a name players see) is listed and left as it is\n" +
        "  a text file that holds old names but is UTF-16 or isn't UTF-8 stops it with a PROBLEM: save it as UTF-8\n" +
        "  kept: every name the project's bej-exceptions.txt lists (or --exceptions <file>; \"Name*\" is a prefix) and each --keep\n" +
        "  the prefix alone (a name put together in code, \"MyMod_\" + x) is renamed too and listed with its line: check\n" +
        "  each one by hand\n" +
        "  without --write nothing is written: it lists what would change. Markdown (.md) and built files (.esm, .esp, .esl,\n" +
        "  .pex) are never changed: edit the docs by hand, then compile and build again\n" +
        "  skipped folders: ones starting with \".\", bin, obj, node_modules and dist\n" +
        "  example: sf-mod-build rename . --from MyMod_ --to BejMM_ --namespace MyMod=BejMM --write\n" +
        "  exit codes: 0 renamed (or would rename), or nothing to rename, 1 a problem stopped it (nothing written),\n" +
        "  2 it couldn't run (a wrong option or folder)";

    public static readonly ArgSpec Spec = new(
        new[] { "--from", "--to", "--namespace", "--exceptions", "--keep" }, new[] { "--write" },
        MaxPositionals: 1, Repeatable: new[] { "--keep" });

    public const string ExceptionsFile = "bej-exceptions.txt";

    /// <summary>Text files the rename reads and may change. Markdown is left out on purpose (history).</summary>
    static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".csx", ".fs", ".vb", ".psc", ".py", ".json", ".jsonc", ".tsv", ".csv", ".txt", ".sh", ".ps1", ".bat",
        ".cmd", ".xml", ".toml", ".yaml", ".yml", ".ini", ".ppj", ".csproj", ".props", ".targets",
    };
    static readonly string[] PluginExtensions = { ".esm", ".esp", ".esl" };
    static readonly Regex NamespacesList = new("\"namespaces\"\\s*:\\s*\\[[^\\]]*\\]", RegexOptions.CultureInvariant);
    static readonly HashSet<string> BuiltExtensions = new(StringComparer.OrdinalIgnoreCase) { ".esm", ".esp", ".esl", ".pex" };
    static readonly HashSet<string> SkippedFolders = new(StringComparer.OrdinalIgnoreCase) { "bin", "obj", "node_modules", "dist" };
    const long MaxTextBytes = 16L * 1024 * 1024;
    const long MaxBuiltBytes = 256L * 1024 * 1024;

    static readonly Regex Identifier = new("^[A-Za-z0-9_]+$", RegexOptions.CultureInvariant);

    internal sealed record Plan(string Root, List<FileChange> Files, List<(string From, string To)> Folders, List<string> Docs,
        List<string> Built, List<string> Warnings, List<string> Problems, SortedDictionary<string, string> Names, SortedSet<string> Kept,
        List<string> MadeInCode, List<(string From, string To)> FileMoves);

    internal sealed record FileChange(string Path, string Relative, byte[] NewBytes, int Names, int NamespaceRefs, bool IsLock, int LockKept);

    public static int Run(ParsedArgs p, TextWriter stdout)
    {
        var from = p.Get("--from");
        var to = p.Get("--to");
        var ns = p.Get("--namespace");
        if ((from == null) != (to == null))
            return Cannot(stdout, "give both --from and --to, for example: --from MyMod_ --to BejMM_");
        if (from == null && ns == null)
            return Cannot(stdout, "say what to rename: --from <old prefix> --to <new prefix>, --namespace <OLD>=<NEW>, or both");
        if (from != null && (!Identifier.IsMatch(from) || !Identifier.IsMatch(to!) || from.Length < 2))
            return Cannot(stdout, "--from and --to take a name prefix of letters, digits and _ (at least 2 characters), for example: --from MyMod_ --to BejMM_");
        if (from != null && from == to)
            return Cannot(stdout, "--from and --to are the same; nothing would change");
        string? nsOld = null, nsNew = null;
        if (ns != null)
        {
            var eq = ns.IndexOf('=');
            if (eq <= 0 || eq == ns.Length - 1 || !Identifier.IsMatch(ns[..eq]) || !Identifier.IsMatch(ns[(eq + 1)..]))
                return Cannot(stdout, "--namespace takes OLD=NEW, each letters, digits and _ only, for example: --namespace MyMod=BejMM");
            (nsOld, nsNew) = (ns[..eq], ns[(eq + 1)..]);
            if (nsOld == nsNew) return Cannot(stdout, "--namespace OLD and NEW are the same; nothing would change");
        }

        var target = Path.GetFullPath(p.Positionals.Count > 0 ? p.Positionals[0] : ".");
        var root = File.Exists(target) ? Path.GetDirectoryName(target)! : target;
        if (!Directory.Exists(root))
            return Cannot(stdout, $"{root} isn't a folder. Give the mod's project folder (the one with sfmod.json or its builder)");

        string? exceptionsPath = p.Get("--exceptions") is { } e ? Path.GetFullPath(e) : null;
        if (exceptionsPath != null && !File.Exists(exceptionsPath))
            return Cannot(stdout, $"{exceptionsPath} isn't a file. Give the mod's bej-exceptions.txt, or leave --exceptions out to use the one in the project folder");
        exceptionsPath ??= File.Exists(Path.Combine(root, ExceptionsFile)) ? Path.Combine(root, ExceptionsFile) : null;
        var keep = new List<string>();
        var fromFile = 0;
        if (exceptionsPath != null)
        {
            foreach (var raw in File.ReadAllLines(exceptionsPath))
            {
                var line = raw.Split('#')[0].Trim();
                if (line.Length == 0) continue;
                keep.Add(line);
                fromFile++;
            }
        }
        keep.AddRange(p.GetAll("--keep").Select(k => k.Trim()));
        if (from != null && keep.FirstOrDefault(k => k.EndsWith('*') && from.StartsWith(k[..^1], StringComparison.Ordinal)) is { } all)
            return Cannot(stdout, $"the keep entry \"{all}\" matches every name that starts with {from}, so nothing would be renamed. Name the inherited records (or a narrower prefix) instead");

        var write = p.Has("--write");
        stdout.WriteLine($"rename: {root}");
        if (from != null) stdout.WriteLine($"  names: {from}... to {to}...");
        if (nsOld != null) stdout.WriteLine($"  script namespace: {nsOld} to {nsNew}");
        stdout.WriteLine(exceptionsPath != null
            ? $"  kept: {fromFile} entries from {Path.GetFileName(exceptionsPath)}, {keep.Count - fromFile} from --keep"
            : $"  kept: no {ExceptionsFile} in the project folder, {keep.Count} entries from --keep");
        if (!write) stdout.WriteLine("  dry run: nothing is written (add --write to change the files)");

        var plan = MakePlan(root, from, to, nsOld, nsNew, keep, exceptionsPath);
        foreach (var f in plan.Files)
        {
            var what = new List<string>();
            if (f.Names > 0) what.Add($"{f.Names} name{(f.Names == 1 ? "" : "s")}");
            if (f.NamespaceRefs > 0) what.Add($"{f.NamespaceRefs} namespace reference{(f.NamespaceRefs == 1 ? "" : "s")}");
            if (f.IsLock) what.Add($"lock keys: {f.Names} renamed, {f.LockKept} kept");
            stdout.WriteLine($"changed  {Common.OneLine(f.Relative)}: {string.Join(", ", what)}");
        }
        foreach (var (a, b) in plan.FileMoves) stdout.WriteLine($"file     {Common.OneLine(a)} -> {Common.OneLine(b)}");
        foreach (var (a, b) in plan.Folders) stdout.WriteLine($"folder   {Common.OneLine(a)} -> {Common.OneLine(b)}");
        foreach (var c in plan.MadeInCode.Distinct()) stdout.WriteLine($"in code  {c}");
        foreach (var d in plan.Docs) stdout.WriteLine($"docs     {d}");
        foreach (var b in plan.Built) stdout.WriteLine($"built    {b}");
        foreach (var w in plan.Warnings.Distinct()) stdout.WriteLine($"WARNING  {w}");
        foreach (var pr in plan.Problems) stdout.WriteLine($"PROBLEM  {pr}");
        foreach (var (o, n) in plan.Names) Log.Write($"rename: {o} -> {n}");
        foreach (var k in plan.Kept) Log.Write($"rename: kept {k}");

        var names = plan.Files.Sum(f => f.Names);
        var refs = plan.Files.Sum(f => f.NamespaceRefs);
        var summary = $"{plan.Names.Count} distinct names ({names} places), {plan.Kept.Count} kept, {refs} namespace references and {plan.Folders.Count} folders in {plan.Files.Count} files";
        if (plan.Problems.Count > 0)
        {
            stdout.WriteLine($"RESULT: NOT RENAMED ({plan.Problems.Count} problem{(plan.Problems.Count == 1 ? "" : "s")}; nothing written). Fix each PROBLEM line, then run again");
            return ExitCodes.Failed;
        }
        if (plan.Files.Count == 0 && plan.Folders.Count == 0 && plan.FileMoves.Count == 0)
        {
            stdout.WriteLine($"RESULT: OK, nothing to rename ({plan.Kept.Count} names kept)");
            return ExitCodes.Ok;
        }
        if (!write)
        {
            stdout.WriteLine($"RESULT: OK, dry run: would rename {summary}. Run again with --write to change them");
            return ExitCodes.Ok;
        }
        string? pending = null;
        try
        {
            foreach (var f in plan.Files)
            {
                pending = f.Path + ".sfmb-rename.tmp";
                File.WriteAllBytes(pending, f.NewBytes);
                File.Move(pending, f.Path, overwrite: true);
                pending = null;
            }
            foreach (var (a, b) in plan.FileMoves)
                File.Move(Path.Combine(root, a), Path.Combine(root, b));
            foreach (var (a, b) in plan.Folders)
                Directory.Move(Path.Combine(root, a), Path.Combine(root, b));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write($"rename: {ex}");
            if (pending != null) try { File.Delete(pending); } catch (Exception de) when (de is IOException or UnauthorizedAccessException) { }
            // the files written so far hold the new names, which a second run takes for clashes, so it can't just go on
            stdout.WriteLine($"RESULT: CANNOT WRITE ({ex.Message}). Files before it may already be renamed: put the project back as it was (from git or your copy), fix what stopped it, then run the same command again");
            return ExitCodes.BadInput;
        }
        stdout.WriteLine($"RESULT: OK, renamed {summary}. Next: compile and build again, then compare the plugin with the last build (sf-mod-check diff) to see that no FormID moved");
        return ExitCodes.Ok;
    }

    static int Cannot(TextWriter stdout, string why)
    {
        stdout.WriteLine($"RESULT: CANNOT RENAME ({why})");
        return ExitCodes.BadInput;
    }

    /// <summary>True when the keep list keeps this name: an exact entry, or an entry ending in * whose start it has.</summary>
    internal static bool Kept(string name, IReadOnlyList<string> keep) =>
        keep.Any(k => k.EndsWith('*') ? name.StartsWith(k[..^1], StringComparison.Ordinal) : name == k);

    /// <summary>Works out every change without writing anything.</summary>
    internal static Plan MakePlan(string root, string? from, string? to, string? nsOld, string? nsNew, IReadOnlyList<string> keep, string? exceptionsPath)
    {
        var plan = new Plan(root, new(), new(), new(), new(), new(), new(), new(StringComparer.Ordinal), new(StringComparer.Ordinal), new(), new());
        var strict = new UTF8Encoding(false, true);
        var nameRx = from == null ? null : new Regex(@"(?<![A-Za-z0-9_])" + Regex.Escape(from) + "[A-Za-z0-9_]*", RegexOptions.CultureInvariant);
        var caseRx = from == null ? null : new Regex(@"(?<![A-Za-z0-9_])" + Regex.Escape(from) + "[A-Za-z0-9_]*", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        // OLD:Script (not "OLD: text"), OLD/ and OLD\, or OLD at the end of a path (Scripts\Source\OLD</Folder>, ...OLD;)
        var nsRx = nsOld == null ? null : new Regex(@"(?<![A-Za-z0-9_])" + Regex.Escape(nsOld) + @"(?=:[A-Za-z_]|[/\\])|(?<=[/\\])" + Regex.Escape(nsOld) + @"(?![A-Za-z0-9_.:\-])",
            RegexOptions.CultureInvariant);
        var nsCaseRx = nsOld == null ? null : new Regex(@"(?<![A-Za-z0-9_])" + Regex.Escape(nsOld) + @"(?=:[A-Za-z_]|[/\\])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        var nsListRx = nsOld == null ? null : new Regex("(?<=\")" + Regex.Escape(nsOld) + "(?=\")", RegexOptions.CultureInvariant);
        // outside sfmod.json, "OLD" as a whole string names the folder only in a path call; elsewhere it may be a name players see
        var pathCall = new Regex(@"\b(?:Path\.(?:Combine|Join)|os\.path\.join)\s*\(", RegexOptions.CultureInvariant);
        var projectFile = Path.GetFullPath(Path.Combine(root, "sfmod.json"));
        // a folder named OLD that holds no scripts (an asset folder, Materials\OLD) doesn't move, so with one in the
        // project a path outside the scripts and sfmod.json may point into it: those paths are listed and left
        var stays = nsOld == null ? null : Folders(root).FirstOrDefault(d => Path.GetFileName(d).Equals(nsOld, StringComparison.OrdinalIgnoreCase) && !HoldsScripts(d, nsOld));
        var staysWhy = stays == null ? null : $"{Common.OneLine(Path.GetRelativePath(root, stays))} is a folder named {nsOld} that holds no scripts and doesn't move, so it may point there. If it names the script folder, change it to {nsNew} by hand";
        // a new prefix that starts with the old one (MyMod_ to MyMod_Bej_) must not rename its own results again
        bool AlreadyNew(string name) => to != null && to.StartsWith(from!, StringComparison.Ordinal) && name.StartsWith(to, StringComparison.Ordinal);

        var texts = new List<(string Path, string Rel, string Text)>();
        // a plugin's name (MyMod_Patch of MyMod_Patch.esm) isn't a record name: players' load orders name the file, and
        // its archives ("MyMod_Patch - Main.ba2") and a builder's ModKey use it too, so it stays wherever it stands
        var plugins = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Files(root))
        {
            var rel = Path.GetRelativePath(root, file);
            var ext = Path.GetExtension(file);
            if (Path.GetFileName(file).Equals(ExceptionsFile, StringComparison.OrdinalIgnoreCase)
                || string.Equals(Path.GetFullPath(file), exceptionsPath, StringComparison.OrdinalIgnoreCase)) continue;
            long size;
            try { size = new FileInfo(file).Length; } catch (IOException) { continue; }
            if (BuiltExtensions.Contains(ext))
            {
                if (from != null && PluginExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase) && Path.GetFileName(file).StartsWith(from, StringComparison.Ordinal))
                    plugins.TryAdd(nameRx!.Match(Path.GetFileName(file)).Value, Path.GetFileName(file));
                if (from == null || size > MaxBuiltBytes) continue;
                var bytes = ReadBytes(file);
                if (bytes != null && bytes.AsSpan().IndexOf(Encoding.ASCII.GetBytes(from)) >= 0)
                    plan.Built.Add($"{Common.OneLine(rel)} still holds {from} names: compile and build again after the rename");
                continue;
            }
            var isDoc = ext.Equals(".md", StringComparison.OrdinalIgnoreCase);
            if (!isDoc && !TextExtensions.Contains(ext)) continue;
            if (size > MaxTextBytes) { Log.Write($"rename: {rel} skipped (over 16 MB)"); continue; }
            var data = ReadBytes(file);
            if (data == null) { plan.Warnings.Add($"{Common.OneLine(rel)} couldn't be read; not changed"); continue; }
            // UTF-16 text (Windows PowerShell 5's > and Out-File write it) isn't changed, so one that holds old names
            // stops the rename: the other files would name the new names while it still names the old ones
            if (data.Length >= 2 && ((data[0] == 0xFF && data[1] == 0xFE) || (data[0] == 0xFE && data[1] == 0xFF)))
            {
                var wide = (data[0] == 0xFF ? Encoding.Unicode : Encoding.BigEndianUnicode).GetString(data, 2, data.Length - 2);
                if ((from != null && wide.Contains(from, StringComparison.Ordinal)) || (nsOld != null && wide.Contains(nsOld, StringComparison.Ordinal)))
                    plan.Problems.Add($"{Common.OneLine(rel)} is UTF-16 text that holds old names, which the rename can't change; save it as UTF-8 and run again");
                continue;
            }
            if (data.AsSpan().IndexOf((byte)0) >= 0) { Log.Write($"rename: {rel} skipped (binary)"); continue; }
            string text;
            try { text = strict.GetString(data); }
            catch (DecoderFallbackException)
            {
                if ((from != null && data.AsSpan().IndexOf(Encoding.ASCII.GetBytes(from)) >= 0) || (nsOld != null && data.AsSpan().IndexOf(Encoding.ASCII.GetBytes(nsOld)) >= 0))
                    plan.Problems.Add($"{Common.OneLine(rel)} isn't UTF-8 text and holds old names, which the rename can't change; save it as UTF-8 and run again");
                continue;
            }
            if (isDoc)
            {
                var n = (nameRx?.Matches(text).Count ?? 0) + (nsRx?.Matches(text).Count ?? 0);
                if (n > 0) plan.Docs.Add($"{Common.OneLine(rel)}: {n} mention{(n == 1 ? "" : "s")} not changed (Markdown; edit by hand where it names a current record)");
                continue;
            }
            texts.Add((file, rel, text));
        }

        // every name already in the files, to catch a rename that would make two names one; EditorIDs and Papyrus ignore
        // case, so a name in another case is the same name (an old name the rename changes anyway doesn't count)
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (to != null)
        {
            var newRx = new Regex(@"(?<![A-Za-z0-9_])" + Regex.Escape(to) + "[A-Za-z0-9_]*", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
            foreach (var t in texts)
                foreach (Match m in newRx.Matches(t.Text))
                    if (!m.Value.StartsWith(from!, StringComparison.Ordinal) || AlreadyNew(m.Value)) existing.Add(m.Value);
            // the name's word is the key (MyMod_Core of MyMod_Core-Patch.esm), since that is what nameRx finds
            var pluginRx = new Regex(@"(?<![A-Za-z0-9_])(" + Regex.Escape(from!) + @"[A-Za-z0-9_]*)[-.A-Za-z0-9_]*\.(?i:es[mpl])(?![A-Za-z0-9_])", RegexOptions.CultureInvariant);
            foreach (var t in texts) foreach (Match m in pluginRx.Matches(t.Text)) plugins.TryAdd(m.Groups[1].Value, m.Value);
        }
        var collisions = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (path, rel, text) in texts)
        {
            int names = 0, refs = 0, lockKept = 0;
            var result = text;
            if (nameRx != null)
            {
                result = nameRx.Replace(result, m =>
                {
                    var name = m.Value;
                    if (AlreadyNew(name)) return name;
                    // --from the namespace word itself (--from MyMod --namespace MyMod=...): its namespace places
                    // (MyMod:Script, MyMod/ in a path) are --namespace's
                    if (name == nsOld && nsRx!.Match(text, m.Index) is { Success: true } ns && ns.Index == m.Index) return name;
                    var kept = Kept(name, keep);
                    var end = m.Index + m.Length;
                    var line = 1 + text.AsSpan(0, m.Index).Count('\n');
                    if (plugins.TryGetValue(name, out var plugin))
                    {
                        var ext4 = text.Substring(end, Math.Min(4, text.Length - end));
                        plan.Warnings.Add(PluginExtensions.Contains(ext4, StringComparer.OrdinalIgnoreCase)
                            ? $"{Common.OneLine(rel)}:{line}: {name}{ext4} is a plugin's file name, so it wasn't renamed (players' load orders name the file); rename the plugin by hand if you mean to"
                            : $"{Common.OneLine(rel)}:{line}: {name} is in the name of the plugin {plugin}, so it wasn't renamed (its archives and ModKey use the plugin's name); rename the plugin by hand if you mean to");
                        return name;
                    }
                    // the prefix alone is a name put together in code ("MyMod_" + x): ours or another author's, so list it
                    if (name == from)
                    {
                        plan.MadeInCode.Add($"{Common.OneLine(rel)}:{line}: {from} alone, a name made in code; {(kept ? "kept (listed to keep)" : $"renamed to {to}")}. Check that this is right for every name it makes");
                    }
                    if (kept) { plan.Kept.Add(name); lockKept++; return name; }
                    var renamed = to + name[from!.Length..];
                    if (existing.Contains(renamed)) collisions.Add($"{name} would become {renamed}, a name the project already has; rename one of them by hand first");
                    // a name in a path is a file or folder's name, and only scripts are moved
                    if (name != from && ((m.Index > 0 && text[m.Index - 1] is '/' or '\\') || (end < text.Length && text[end] is '/' or '\\')))
                        plan.MadeInCode.Add($"{Common.OneLine(rel)}:{line}: {name} in a path, renamed to {renamed}. Only scripts are moved, so rename that file or folder too (or keep the name with --keep {name})");
                    plan.Names[name] = renamed;
                    names++;
                    return renamed;
                });
                foreach (Match m in caseRx!.Matches(text))
                    if (!m.Value.StartsWith(from!, StringComparison.Ordinal) && !(to != null && m.Value.StartsWith(to, StringComparison.OrdinalIgnoreCase)))
                        plan.Warnings.Add($"{Common.OneLine(rel)}: {m.Value} starts with {from} in another case, so it wasn't renamed (Papyrus and EditorIDs ignore case: check it by hand)");
            }
            if (nsRx != null)
            {
                // OLD:Script names a script; OLD/ and OLD\ outside a script may be an asset folder (Materials\OLD\x.mat)
                // the rename doesn't move, so each of those is listed with its line
                var isScript = Path.GetExtension(path).Equals(".psc", StringComparison.OrdinalIgnoreCase);
                var isProject = string.Equals(Path.GetFullPath(path), projectFile, StringComparison.OrdinalIgnoreCase);
                var before = result;
                result = nsRx.Replace(before, m =>
                {
                    var end = m.Index + m.Length;
                    var next = end < before.Length ? before[end] : '\n';
                    var line = 1 + before.AsSpan(0, m.Index).Count('\n');
                    // a path that goes on after a space may name something else ("dist/OLD - Main.ba2"), so it stays
                    if (next is ' ' or '\t')
                    {
                        plan.MadeInCode.Add($"{Common.OneLine(rel)}:{line}: {nsOld} in a path before a space, so it wasn't renamed. If it names the script folder, change it to {nsNew} by hand");
                        return m.Value;
                    }
                    var sep = next is ':' or '/' or '\\' ? next.ToString() : "";
                    if (!isScript && !isProject && sep != ":" && staysWhy != null)
                    {
                        plan.MadeInCode.Add($"{Common.OneLine(rel)}:{line}: {nsOld}{(sep.Length > 0 ? sep + " in a path" : " at the end of a path")}, not renamed: {staysWhy}");
                        return m.Value;
                    }
                    refs++;
                    if (!isScript && sep != ":")
                    {
                        plan.MadeInCode.Add(sep.Length > 0
                            ? $"{Common.OneLine(rel)}:{line}: {nsOld}{sep} in a path, renamed to {nsNew}{sep}. Only script folders move, so check that it points into one (an asset folder keeps its name)"
                            : $"{Common.OneLine(rel)}:{line}: {nsOld} at the end of a path, renamed to {nsNew}. Only script folders move, so check that it names one (an asset folder keeps its name)");
                    }
                    return nsNew!;
                });
                foreach (Match m in nsCaseRx!.Matches(text))
                    if (m.Value != nsOld)
                        plan.Warnings.Add($"{Common.OneLine(rel)}: {m.Value}{text[m.Index + m.Length]} is the namespace {nsOld} in another case, so it wasn't renamed (Papyrus and Windows paths ignore case: change it to {nsNew} by hand)");
                // the namespace as a whole string names its folder: sfmod.json's "namespaces": ["OLD"] (the plugin's
                // and each part's; nothing else there, so a "name" that is the same word stays), and a builder's
                // Path.Combine(scripts, "OLD", ...), which is listed; elsewhere it may be a name players see, so it
                // is listed and left
                var input = result;
                result = isProject
                    ? NamespacesList.Replace(input, list => nsListRx!.Replace(list.Value, _ => { refs++; return nsNew!; }))
                    : nsListRx!.Replace(input, m =>
                    {
                        var start = input.LastIndexOf('\n', Math.Max(0, m.Index - 1)) + 1;
                        var line = 1 + input.AsSpan(0, m.Index).Count('\n');
                        if (!pathCall.IsMatch(input.AsSpan(start, m.Index - start).ToString()))
                        {
                            plan.MadeInCode.Add($"{Common.OneLine(rel)}:{line}: \"{nsOld}\" alone, not in a path call, so it wasn't renamed. If it names the script folder, change it to \"{nsNew}\" by hand");
                            return m.Value;
                        }
                        if (staysWhy != null)
                        {
                            plan.MadeInCode.Add($"{Common.OneLine(rel)}:{line}: \"{nsOld}\" in a path call, not renamed: {staysWhy}");
                            return m.Value;
                        }
                        refs++;
                        plan.MadeInCode.Add($"{Common.OneLine(rel)}:{line}: \"{nsOld}\" alone, a namespace folder named in code; renamed to \"{nsNew}\". Check that it names the script folder");
                        return nsNew!;
                    });
            }
            if (names == 0 && refs == 0) continue;
            var isLock = Path.GetFileName(path).Equals("ids.lock.json", StringComparison.OrdinalIgnoreCase);
            plan.Files.Add(new FileChange(path, rel, strict.GetBytes(result), names, refs, isLock, isLock ? lockKept : 0));
        }
        plan.Problems.AddRange(collisions);

        // a script named with the prefix (ScriptName MyMod_QuestScript) must keep its file name equal to its name
        if (from != null)
        {
            // Papyrus and file names ignore case, so MyMod_QuestScript is in mymod_questscript.psc too
            // (one name may be spelled in two cases, MyMod_QuestScript and MyMod_Questscript: the first one counts)
            var renamedNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (old, renamed) in plan.Names) renamedNames.TryAdd(old, renamed);
            foreach (var (path, rel, _) in texts.Where(t => Path.GetExtension(t.Path).Equals(".psc", StringComparison.OrdinalIgnoreCase)))
            {
                var name = Path.GetFileNameWithoutExtension(path);
                if (!renamedNames.TryGetValue(name, out var renamed)) continue;
                var dest = Path.Combine(Path.GetDirectoryName(path)!, renamed + Path.GetExtension(path));
                var relB = Path.GetRelativePath(root, dest);
                if (File.Exists(dest)) plan.Problems.Add($"{Common.OneLine(rel)} can't be renamed to {Common.OneLine(relB)}: that file is already there; merge them by hand first");
                else plan.FileMoves.Add((rel, relB));
            }

            // any other file or folder named with a renamed name (a builder's .csproj, an asset folder) would keep its
            // name while the files that name it change, so it stops the rename (built files are made again)
            // (a script folder --namespace moves is left out: --from MyMod with --namespace MyMod=...)
            var onDisk = Folders(root).Where(d => !IsNamespaceFolder(d, nsOld)).Select(d => (d, Path.GetFileName(d)))
                .Concat(Files(root).Where(f => !BuiltExtensions.Contains(Path.GetExtension(f)) && !Path.GetExtension(f).Equals(".psc", StringComparison.OrdinalIgnoreCase))
                    .Select(f => (f, Path.GetFileNameWithoutExtension(f))));
            // each name the rename finds in the file name counts (MyMod_Lines of MyMod_Lines.dialogue.tsv), in any case
            var nameInFileRx = new Regex(nameRx!.ToString(), nameRx.Options | RegexOptions.IgnoreCase);
            foreach (var (item, fileName) in onDisk)
            {
                var name = nameInFileRx.Matches(fileName).Select(m => m.Value).FirstOrDefault(renamedNames.ContainsKey);
                if (name != null)
                    plan.Problems.Add($"{Common.OneLine(Path.GetRelativePath(root, item))} has {name} in its name, which the rename would change where the files name it, but only scripts are moved. Rename it to {renamedNames[name]} by hand first, or keep the name with --keep {name}");
            }
        }

        if (nsOld != null)
        {
            foreach (var dir in Folders(root).Where(d => IsNamespaceFolder(d, nsOld)).OrderByDescending(d => d.Length))
            {
                var dest = Path.Combine(Path.GetDirectoryName(dir)!, nsNew!);
                var relA = Path.GetRelativePath(root, dir);
                var relB = Path.GetRelativePath(root, dest);
                // a folder that differs only by case is the same folder on Windows; Directory.Move handles that
                if (Directory.Exists(dest) && !string.Equals(dir, dest, StringComparison.OrdinalIgnoreCase))
                    plan.Problems.Add($"{Common.OneLine(relA)} can't move to {Common.OneLine(relB)}: that folder is already there; merge them by hand first");
                else plan.Folders.Add((relA, relB));
            }
        }
        return plan;
    }

    /// <summary>True for a script folder --namespace moves: named OLD in any case (Papyrus and Windows ignore it), with scripts.</summary>
    static bool IsNamespaceFolder(string dir, string? nsOld) =>
        nsOld != null && Path.GetFileName(dir).Equals(nsOld, StringComparison.OrdinalIgnoreCase) && HoldsScripts(dir, nsOld);

    static readonly EnumerationOptions Deep =new() { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };

    /// <summary>True when the folder named OLD is a script namespace folder: it holds .psc or .pex files itself, or a
    /// .psc further down whose ScriptName is OLD:Sub:...:File, the namespace its path says (OLD\Quests\Foo.psc).</summary>
    static bool HoldsScripts(string dir, string nsOld)
    {
        foreach (var f in Directory.EnumerateFiles(dir, "*", Deep))
        {
            var x = Path.GetExtension(f);
            var isPsc = x.Equals(".psc", StringComparison.OrdinalIgnoreCase);
            if (!isPsc && !x.Equals(".pex", StringComparison.OrdinalIgnoreCase)) continue;
            var sub = Path.GetRelativePath(dir, Path.GetDirectoryName(f)!);
            if (sub == ".") return true;
            if (!isPsc) continue;
            var expected = nsOld + ":" + sub.Replace('\\', ':').Replace('/', ':') + ":" + Path.GetFileNameWithoutExtension(f);
            var bytes = ReadBytes(f);
            // (a byte order mark isn't white space to \s, so it is dropped first)
            if (bytes != null && Regex.IsMatch(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'), @"^\s*ScriptName\s+" + Regex.Escape(expected) + @"(?![A-Za-z0-9_:])",
                    RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Multiline))
                return true;
        }
        return false;
    }

    static byte[]? ReadBytes(string file)
    {
        try { return File.ReadAllBytes(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write($"rename: {file}: {e.Message}"); return null; }
    }

    static readonly EnumerationOptions Shallow = new() { RecurseSubdirectories = false, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };

    /// <summary>Every folder under root (root left out) that the rename looks in: no linked folders, none starting with
    /// "." and none named bin, obj, node_modules or dist.</summary>
    static IEnumerable<string> Folders(string root)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            foreach (var sub in Directory.EnumerateDirectories(dir, "*", Shallow).OrderBy(s => s, StringComparer.Ordinal))
            {
                var name = Path.GetFileName(sub);
                if (name.StartsWith('.') || SkippedFolders.Contains(name)) continue;
                yield return sub;
                stack.Push(sub);
            }
        }
    }

    static IEnumerable<string> Files(string root) =>
        new[] { root }.Concat(Folders(root))
            .SelectMany(d => Directory.EnumerateFiles(d, "*", Shallow))
            .OrderBy(f => f, StringComparer.Ordinal);
}
