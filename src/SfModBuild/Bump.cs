// sf-mod-build bump <new version> [sfmod.json] [--write]: changes a mod's version in sfmod.json and in every place its
// "bump" section names, each a file and a piece of its text with {version} (or {number}) where the version stands. Each
// place must be there exactly once with the version sfmod.json has now, or nothing is written: a place that fell behind
// at an earlier bump, or a pattern that fits two places, is a PROBLEM and never a guess. Every other line that names the
// old version is listed and left, since only the author knows which of them is history. The write is all or nothing: when
// one file can't be written, the ones before it are put back.
// Exit 0 when it changed (or would change) the version, 1 when a problem stopped it, 2 when it can't run.
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SfModBuild;

internal static class Bump
{
    public const string Usage =
        "usage: sf-mod-build bump <new version> [<sfmod.json or its folder>] [--write] [--verbose] [--log <file>]\n" +
        "  changes the mod's version in sfmod.json and in every place its \"bump\" section names, and lists each one:\n" +
        "    \"bump\": {\n" +
        "      \"number\": [1000, 100, 1],\n" +
        "      \"places\": {\n" +
        "        \"README.md\": [\"Version: {version}\"],\n" +
        "        \"Scripts/Source/MYM/MyQuestScript.psc\": [\"ModVersion = \\\"{version}\\\"\", \"VersionNumber = {number}\"]\n" +
        "      }\n" +
        "    }\n" +
        "  a place is a file and a piece of its text, with {version} where the version stands. The rest of the piece must\n" +
        "  be the file's own text, letter for letter, and must be there once. {version} also finds a version written for\n" +
        "  a log rule (0\\.1\\.0 or 0\\\\.1\\\\.0) and keeps it written that way\n" +
        "  {number} is the version as one number: \"number\" says what each part counts (0.8.7 with [1000, 100, 1] is 807)\n" +
        "  when a place doesn't hold the version sfmod.json has now, it says what is there and writes nothing\n" +
        "  every other line that names the old version is listed as \"left\" for you to read, and never changed; CHANGELOG,\n" +
        "  HISTORY and NOTES files (.md) get one line with a count. An old {number} elsewhere isn't searched for\n" +
        "  searched for the old version: files with no extension and Dockerfiles, and these types, each up to 16 MB:\n" +
        "    .bat .bbcode .cmd .cs .csproj .css .csv .csx .dockerfile .fs .fsproj .htm .html .ini .iss .js .json .jsonc\n" +
        "    .md .nuspec .ppj .props .ps1 .psc .pubxml .py .sh .targets .toml .tsv .txt .vb .vbproj .wxs .xml .yaml .yml\n" +
        "  not searched: folders starting with \".\", bin, obj, node_modules, dist, the build's output folders, a\n" +
        "  folder kit made, and a subfolder with its own sfmod.json (another mod); a file named in\n" +
        "  places is always searched\n" +
        "  without --write nothing is written: it lists what would change\n" +
        "  example: sf-mod-build bump 0.1.1 --write\n" +
        "  exit codes: 0 changed (or would change), 1 a problem stopped it (nothing written), 2 it couldn't run (a wrong\n" +
        "  version, option or project file, or a file that can't be written)";

    public static readonly ArgSpec Spec = new(Array.Empty<string>(), new[] { "--write" }, MaxPositionals: 2);

    /// <summary>The file types searched for the old version: retarget's, web pages and files with no extension
    /// (VERSION, LICENSE). The help and the README list them.</summary>
    internal static readonly IReadOnlyList<string> SearchedExtensions =
        Rename.TextExtensions.Concat(Retarget.MoreTextExtensions).Concat(new[] { "", ".html", ".htm", ".css", ".js", ".bbcode" }).ToList();

    static readonly Regex Placeholder = new(@"\{(version|number)\}", RegexOptions.CultureInvariant);
    const string Dot = @"\\{0,2}\.";   // 0.1.0, and 0\.1\.0 or 0\\.1\\.0 in a log rule
    const string AnyVersion = "[0-9]+(?:" + Dot + "[0-9]+){0,3}";

    public static int Run(ParsedArgs p, TextWriter stdout)
    {
        if (p.Positionals.Count == 0) return Cannot(stdout, "say the new version first, for example: sf-mod-build bump 0.1.1");
        var to = p.Positionals[0];
        if (!SfModProject.IsVersion(to))
            return Cannot(stdout, $"\"{Common.OneLine(to)}\" isn't a version made of numbers and dots. The new version comes first, then the project, for example: sf-mod-build bump 0.1.1 MyMod");
        p.Positionals.RemoveAt(0);
        var project = Common.LoadProject(p, stdout, "CANNOT BUMP");
        if (project == null) return ExitCodes.BadInput;
        var from = project.Version;
        if (from == to)
            return Cannot(stdout, $"{Common.OneLine(project.File)} already has version {to}. If other places still have an older one, put that older version back in sfmod.json, then run bump again");

        var write = p.Has("--write");
        stdout.WriteLine($"bump: {Common.OneLine(project.Folder)}");
        stdout.WriteLine($"  version: {from} to {to}");
        var problems = new List<string>();
        var warnings = new List<string>();
        string? number = null, newNumber = null;   // null: bump.number can't hold the version now, or either of the two
        if (project.BumpNumber.Count > 0)
        {
            var now = Number(from, project.BumpNumber, out var whyNow);
            var next = Number(to, project.BumpNumber, out var whyNext);
            if (whyNow == null) number = now;
            if ((whyNow ?? whyNext) is { } why) problems.Add(why);
            else stdout.WriteLine($"  number: {number} to {newNumber = next}");
        }
        if (!write) stdout.WriteLine("  dry run: nothing is written (add --write to change the files)");
        if (Compare(to, from) < 0) warnings.Add($"{to} is lower than {from}, the version now");

        var files = new List<Retarget.Source>();
        var own = Read(project, project.File, problems);
        if (own != null)
        {
            files.Add(own);
            if (VersionValue(own.Text, from) is { } at) own.Edits.Add(new Retarget.Edit(at, from.Length, to, ""));
            else problems.Add($"{SfModProject.FileName}: its \"version\" is written with escapes; write it plainly, as \"version\": \"{from}\"");
        }
        foreach (var (path, patterns) in project.BumpPlaces)
        {
            var file = Common.Same(path, project.File) ? own : Read(project, path, problems);
            if (file == null) continue;
            if (file != own) files.Add(file);
            foreach (var pattern in patterns) PlanPlace(file, pattern, from, to, number, newNumber, problems);
        }

        var changed = files.SelectMany(f => f.Edits.Select(e => f.Line(e.Start)).Distinct().Order().Select(line => (File: f, Line: line))).ToList();
        foreach (var f in files)
        {
            var after = f.Edited().Split('\n');   // an edit never adds or removes a line
            foreach (var (_, line) in changed.Where(c => c.File == f))
            {
                // a long line is cut around its first change, which stands where it did in the old line
                var at = f.Edits.Where(e => f.Line(e.Start) == line).Min(e => e.Start);
                var column = at == 0 ? 0 : at - (f.Text.LastIndexOf('\n', at - 1) + 1);
                stdout.WriteLine($"changed  {Common.OneLine(f.Relative)}:{line}: {Common.OneLine(Retarget.Shown(after[line - 1], column))}");
            }
        }
        var left = ListLeft(project, from, to, files, stdout, warnings);
        if (left > 0 && project.BumpPlaces.Count == 0)
            stdout.WriteLine("note     to have bump change some of the lines left, name them in sfmod.json's \"bump\" section (sf-mod-build bump --help shows one)");
        foreach (var w in warnings) stdout.WriteLine($"WARNING  {w}");
        foreach (var pr in problems) stdout.WriteLine($"PROBLEM  {pr}");

        if (problems.Count > 0)
        {
            stdout.WriteLine($"RESULT: NOT BUMPED ({Count(problems.Count, "problem")}; nothing written). Fix each PROBLEM line, then run again");
            return ExitCodes.Failed;
        }
        var made = $"{Count(changed.Count, "line")} in {Count(changed.Select(c => c.File).Distinct().Count(), "file")}; {Count(left, "line")} left";
        if (!write)
        {
            stdout.WriteLine($"RESULT: OK, dry run: would change {made}. Run again with --write to change them");
            return ExitCodes.Ok;
        }
        if (WriteAll(files) is { } failed) return Cannot(stdout, failed);
        stdout.WriteLine($"RESULT: OK, {from} is now {to}: changed {made}. Next: read the lines left, add the CHANGELOG entry, then build");
        return ExitCodes.Ok;
    }

    static int Cannot(TextWriter stdout, string why)
    {
        stdout.WriteLine($"RESULT: CANNOT BUMP ({why})");
        return ExitCodes.BadInput;
    }

    static string Count(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";

    static int Compare(string a, string b)
    {
        var (x, y) = (a.Split('.'), b.Split('.'));
        for (var i = 0; i < Math.Max(x.Length, y.Length); i++)
            if (Part(x, i).CompareTo(Part(y, i)) is not 0 and var c) return c;
        return 0;
    }

    static BigInteger Part(string[] parts, int i) => i < parts.Length ? BigInteger.Parse(parts[i]) : 0;

    /// <summary>The version as one number (0.8.7 with 1000, 100, 1 is 807), and why it has none: too many parts, or a
    /// part so high that another version has the same number (0.10.0 and 1.0.0 would both be 1000).</summary>
    static string Number(string version, IReadOnlyList<int> weights, out string? why)
    {
        why = null;
        var parts = version.Split('.');
        BigInteger sum = 0;
        for (var i = 0; i < Math.Max(parts.Length, weights.Count); i++)
        {
            var part = Part(parts, i);
            if (i >= weights.Count || (i > 0 && part * weights[i] >= weights[i - 1]))
                why ??= $"{SfModProject.FileName}: bump.number [{string.Join(", ", weights)}] can't hold {version}: "
                    + (i >= weights.Count ? $"it has {weights.Count} number(s) for {parts.Length} parts" : $"{part} times {weights[i]} reaches {weights[i - 1]}, which counts the part before it")
                    + ". Change bump.number (for example [10000, 100, 1]) and write the old version's new number in the files by hand first";
            else sum += part * weights[i];
        }
        return sum.ToString();
    }

    /// <summary>A file bump changes, or null with a PROBLEM.</summary>
    static Retarget.Source? Read(SfModProject project, string path, List<string> problems)
    {
        var rel = Path.GetRelativePath(project.Folder, path);
        var shown = Common.OneLine(rel);
        if ((new FileInfo(path).LinkTarget is { } to ? $"is a link to {to}" : Common.LinkOnTheWay(project.Folder, path)) is { } link)
        {
            problems.Add($"{shown} {Common.OneLine(link)}; bump changes only the mod's own files, so put the file itself there");
            return null;
        }
        if (!File.Exists(path)) { problems.Add($"{shown} (in bump.places) isn't there; correct its name in {SfModProject.FileName}, or take it out"); return null; }
        if (Rename.ReadBytes(path) is not { } data) { problems.Add($"{shown} couldn't be read; close the program that holds it, or check its permissions, and run again"); return null; }
        if (Retarget.Decode(data, out var utf8) is { } text && utf8) return new Retarget.Source(path, rel, text, utf8, false, false);
        problems.Add($"{shown} isn't UTF-8 text, so it can't be changed; save it as UTF-8 and run again");
        return null;
    }

    /// <summary>Where the project's top-level "version" value starts in its text, found by its place in the JSON.</summary>
    static int? VersionValue(string text, string version)
    {
        var mark = text.StartsWith('\uFEFF') ? 1 : 0;
        var bytes = Encoding.UTF8.GetBytes(text[mark..]);
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != 1 || !reader.ValueTextEquals("version")) continue;
            reader.Read();
            var start = mark + Encoding.UTF8.GetCharCount(bytes, 0, (int)reader.TokenStartIndex) + 1;
            return string.CompareOrdinal(text, start, version, 0, version.Length) == 0 ? start : null;
        }
        return null;
    }

    // around a version in text, so that it isn't a piece of a longer one (0.1.1 isn't in 0.1.10 or 10.1.1)
    const string Starts = "(?<![0-9])(?<![0-9]" + Dot + ")", Ends = "(?!(?:" + Dot + ")?[0-9])";
    static string Exact(string version) => string.Join(Dot, version.Split('.'));

    /// <summary>A place's text as a search, with a group (p0, p1, ...) for each placeholder. The place's own text says
    /// where a version starts and ends. Only where the place starts or ends with one, or with nothing but dots and
    /// digits beside it ("0.{version}", "{version}."), could a longer version go on, so what is around it counts too.</summary>
    static Regex Search(string pattern, string version, string number)
    {
        var (sb, last, n) = (new StringBuilder(), 0, 0);
        if (Regex.IsMatch(pattern, @"\A[0-9.\\]*\{(?:version|number)\}")) sb.Append(Starts);
        foreach (Match m in Placeholder.Matches(pattern))
        {
            sb.Append(Regex.Escape(pattern[last..m.Index]));
            sb.Append($"(?<p{n++}>{(m.Groups[1].Value == "version" ? version : number)})");
            last = m.Index + m.Length;
        }
        sb.Append(Regex.Escape(pattern[last..]));
        if (Regex.IsMatch(pattern, @"\{(?:version|number)\}[0-9.\\]*\z")) sb.Append(pattern[^1] == '.' ? "(?![0-9])" : Ends);
        return new Regex(sb.ToString(), RegexOptions.CultureInvariant);
    }

    static void PlanPlace(Retarget.Source file, string pattern, string from, string to, string? number, string? newNumber, List<string> problems)
    {
        if (number == null && pattern.Contains("{number}")) return;   // its PROBLEM is listed
        var found = Search(pattern, Exact(from), number ?? "").Matches(file.Text);
        var name = $"{Common.OneLine(file.Relative)}: \"{Common.OneLine(pattern)}\"";
        if (found.Count == 0)
        {
            var other = Search(pattern, AnyVersion, "[0-9]+").Match(file.Text);
            problems.Add(other.Success
                ? $"{name} doesn't have {from}{(pattern.Contains("{number}") ? $" (number {number})" : "")}: line {file.Line(other.Index)} has {Common.OneLine(other.Value)}. Correct that line by hand first"
                : $"{name} isn't in the file. Correct the text in {SfModProject.FileName}'s bump.places so that it matches one line");
            return;
        }
        if (found.Count > 1)
        {
            problems.Add($"{name} is there {found.Count} times (lines {string.Join(", ", found.Take(5).Select(m => file.Line(m.Index)))}{(found.Count > 5 ? ", ..." : "")}). Make the text longer so that it fits one place, or name each place");
            return;
        }
        var kinds = Placeholder.Matches(pattern);
        for (var i = 0; i < kinds.Count; i++)
        {
            var g = found[0].Groups[$"p{i}"];
            // two patterns can name one place, such as sfmod.json's own version
            if (file.Edits.Any(e => e.Start == g.Index)) continue;
            var isVersion = kinds[i].Groups[1].Value == "version";
            if (!isVersion && newNumber == null) continue;   // its PROBLEM is listed
            var text = newNumber ?? "";
            if (isVersion)
            {
                var dot = g.Value.IndexOf('.');
                text = to.Replace(".", (dot < 0 ? "" : g.Value[from.IndexOf('.')..dot]) + ".");   // \. stays \.
            }
            file.Edits.Add(new Retarget.Edit(g.Index, g.Length, text, ""));
        }
    }

    /// <summary>Lists each line that still names the old version after the edits, and returns how many.</summary>
    static int ListLeft(SfModProject project, string from, string to, List<Retarget.Source> files, TextWriter stdout, List<string> warnings)
    {
        if (!from.Contains('.'))
        {
            stdout.WriteLine($"note     {from} is only one number, so the other files weren't searched for it");
            return 0;
        }
        // 0.1.0.0 is 0.1.0 too, as .NET writes an assembly's version; but from 1.0 to 1.0.0, 1.0.0 is the new version
        var zeros = to.StartsWith(from + ".", StringComparison.Ordinal) && Regex.IsMatch(to[from.Length..], @"\A(?:\.0)+\z") ? $"{{0,{(to.Length - from.Length) / 2 - 1}}}" : "*";
        var old = new Regex($"{Starts}{Exact(from)}(?:{Dot}0){zeros}{Ends}", RegexOptions.CultureInvariant);
        var folders = Rename.Folders(project.Folder).ToList();
        var skip = new List<string> { project.Dist, project.Stage, project.CreationsOut };
        if (project.Voice != null) skip.Add(project.Voice.Out);
        foreach (var other in folders.Where(d => File.Exists(Path.Combine(d, SfModProject.FileName))))
        {
            Log.Write($"bump: {other} not searched (another mod: it has its own {SfModProject.FileName})");
            skip.Add(other);
        }
        folders.RemoveAll(d => skip.Any(s => Common.Same(Common.Full(d), Common.Full(s)) || Common.Under(Common.Full(d), Common.Full(s))));

        var left = 0;
        var search = Rename.Files(project.Folder, folders)
            .Where(f => Retarget.IsSearched(f) || SearchedExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)).ToList();
        // a file bump edits is searched whatever its folder and type
        search.AddRange(files.Select(f => f.Path).Where(f => !search.Any(s => Common.Same(s, f))).ToList());
        foreach (var path in search)
        {
            if (Log.FilePath is { } log && Common.Same(Path.GetFullPath(path), log)) continue;
            if (Common.Same(Common.Full(path), Common.UnfinishedMark(project))) continue;   // a failed step's mark, never edited by hand
            var rel = Path.GetRelativePath(project.Folder, path);
            var shown = Common.OneLine(rel);
            var text = files.FirstOrDefault(f => Common.Same(f.Path, path))?.Edited();
            if (text == null)
            {
                if (new FileInfo(path).Length > Rename.MaxTextBytes) { Log.Write($"bump: {rel} not searched (over 16 MB)"); continue; }
                if (Rename.ReadBytes(path) is not { } data)
                {
                    if (!Rename.IsReportBeingWritten(path)) warnings.Add($"{shown} couldn't be read; not searched");
                    continue;
                }
                text = Retarget.Decode(data, out _);
                if (text == null) continue;
                if (Rename.OwnOutput.IsMatch(text)) { Log.Write($"bump: {rel} not searched (sf-mod-build's own report or log)"); continue; }
            }
            var source = new Retarget.Source(path, rel, text, true, false, false);
            var hits = old.Matches(text).GroupBy(m => source.Line(m.Index)).Select(g => (Line: g.Key, g.First().Index)).ToList();
            if (hits.Count == 0) continue;
            if (Retarget.HistoryFile.IsMatch(source.Name))
            {
                stdout.WriteLine($"history  {shown}: {hits.Count} {(hits.Count == 1 ? "line names" : "lines name")} {from}; not listed");
                continue;
            }
            foreach (var (line, index) in hits) stdout.WriteLine($"left     {shown}:{line}: {Common.OneLine(Retarget.Shown(text, index))}");
            left += hits.Count;
        }
        return left;
    }

    /// <summary>Writes every edited file, or none: when one fails, the ones before it get their old text back. Null when
    /// done, else why it failed.</summary>
    static string? WriteAll(List<Retarget.Source> files)
    {
        const string temp = ".sfmb-bump.tmp";
        var done = new List<Retarget.Source>();
        var utf8 = new UTF8Encoding(false);
        foreach (var f in files.Where(f => f.Edits.Count > 0))
        {
            try { Rename.ReplaceFile(f.Path, utf8.GetBytes(f.Edited()), temp); done.Add(f); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Write($"bump: {f.Path}: {e}");
                var stuck = new List<string>();
                foreach (var d in done)
                    try { Rename.ReplaceFile(d.Path, utf8.GetBytes(d.Text), temp); }
                    catch (Exception e2) when (e2 is IOException or UnauthorizedAccessException) { Log.Write($"bump: {d.Path}: {e2}"); stuck.Add(Common.OneLine(d.Relative)); }
                return $"{Common.OneLine(f.Relative)} couldn't be written: {e.Message} "
                    + (stuck.Count == 0 ? "No file was changed. Close the program that holds it, or clear its read-only mark, then run again"
                        : $"These files have the new version and couldn't be put back: {string.Join(", ", stuck)}. Restore them from git or your copy, then run again");
            }
        }
        return null;
    }
}
