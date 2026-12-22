// sf-mod-build description --check <description file> --format <format file> [--live <saved text>]: checks a Nexus
// Mods description (BBCode) against a house format the user writes in a JSON file, and compares its sentences with a
// copy of the live page's text that the user saved. Offline and read only: it writes no file.
// The format file's keys, all optional (but at least one): "header" (a header line with {title} where the name goes)
// and "sections" (the header names, in order), which go together, "listIntro" (true: a sentence before each list), "itemEnd"
// (the characters a list item may end with), "lines" (lines that must be there), "strayBrackets" (true: no [ or ]
// but BBCode tags), "forbidden" (text that may not appear), "allowed" (names that may, though they hold a bracket or
// a forbidden mark). A [list] inside a list is always a PROBLEM: Nexus shows the outer list's later items twice.
// Exit 0 nothing found, 1 a PROBLEM or a sentence in only one text, 2 bad input.
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SfModBuild;

internal static class DescriptionCheck
{
    internal sealed record Format(string? Header, IReadOnlyList<string> Sections, bool ListIntro, string? ItemEnd,
        IReadOnlyList<string> Lines, bool StrayBrackets, IReadOnlyList<string> Forbidden, IReadOnlyList<string> Allowed);

    internal sealed record Finding(int Line, string Text);

    internal sealed record Sentence(int Line, string Text);

    static readonly Regex Tag = new(
        @"\[/?(?:b|i|u|s|url|color|size|font|list|center|left|right|quote|img|youtube|spoiler|heading|line|code)(?:=[^\[\]\n]*)?\]|\[/?\*\]",
        RegexOptions.IgnoreCase);
    static readonly Regex CodeBlock = new(@"(?<=\[code(?:=[^\[\]\n]*)?\]).*?(?=\[/code\])", RegexOptions.IgnoreCase | RegexOptions.Singleline);
    // the tags that open, close or end a list and its items
    static readonly Regex ListTag = new(@"\[list(?:=[^\[\]\n]*)?\]|\[/list\]|\[\*\]|\[/\*\]", RegexOptions.IgnoreCase);
    static readonly Regex EmptyCode = new(@"\[code(?:=[^\[\]\n]*)?\]\n*\[/code\]", RegexOptions.IgnoreCase);

    // a picture or video: what its tags hold is an address or ID, not text on the page
    static readonly Regex Media = new(@"\[(img|youtube)(?:=[^\[\]\n]*)?\].*?\[/\1\]", RegexOptions.IgnoreCase);
    // the tags that stay within a line; the page starts a new line at every other one
    static readonly Regex InlineTag = new(@"^\[/?(?:b|i|u|s|url|color|size|font|img)\b", RegexOptions.IgnoreCase);

    // tags, pictures and videos at the end of a text, which may be on lines of their own: they say nothing themselves
    static readonly Regex EndTags = new(
        @"(?:\s*(?:\[/?(?:b|i|u|s|url|color|size|font|center|left|right|spoiler)(?:=[^\[\]\n]*)?\]|\[(img|youtube)(?:=[^\[\]\n]*)?\][^\[\]]*\[/\1\]))+\z",
        RegexOptions.IgnoreCase);

    static string Visible(string s) => Tag.Replace(Media.Replace(s, ""), "").Trim();

    static int Cannot(TextWriter stdout, string why)
    {
        stdout.WriteLine(Common.OneLine($"RESULT: CANNOT CHECK ({why})."));
        return ExitCodes.BadInput;
    }

    public static int Run(ParsedArgs p, TextWriter stdout)
    {
        var check = p.Get("--check");
        if (check == null)
            return Cannot(stdout, "--format and --live go with --check. Fix: add --check <description file>");
        if (p.Positionals.Count > 0 || p.Get("--features") != null || p.Get("--out") != null)
            return Cannot(stdout, "--check reads only the files it is given, so it takes no sfmod.json, --features or --out. Fix: leave them off");
        if (p.Get("--format") is not { } formatFile)
            return Cannot(stdout, "--check needs the format to check against. Fix: add --format <format file>");

        if (Read(Path.GetFullPath(formatFile), stdout, out var json) is { } code) return code;
        var format = Parse(json, out var wrong);
        if (format == null) return Cannot(stdout, $"{Path.GetFullPath(formatFile)}: {wrong}");
        var file = Path.GetFullPath(check);
        if (Read(file, stdout, out var text) is { } code2) return code2;
        if (text.Trim().Length == 0) return Cannot(stdout, $"{file} is empty. Fix: give the description's BBCode file");
        string? live = null, liveFile = null;
        if (p.Get("--live") is { } l)
        {
            liveFile = Path.GetFullPath(l);
            if (Read(liveFile, stdout, out live) is { } code3) return code3;
            if (live.Trim().Length == 0) return Cannot(stdout, $"{liveFile} is empty. Fix: save the page's text in it");
        }

        stdout.WriteLine(Common.OneLine($"checked: {file}"));
        var found = Check(text, format);
        foreach (var f in found)
            stdout.WriteLine(Common.OneLine(f.Line > 0 ? $"PROBLEM: line {f.Line}: {f.Text}" : $"PROBLEM: {f.Text}"));
        List<Sentence> onlyFile = new(), onlyLive = new();
        if (live != null)
        {
            stdout.WriteLine(Common.OneLine($"compared with: {liveFile}"));
            var a = Sentences(text);
            var b = Sentences(live);
            onlyFile = Missing(a, b);
            onlyLive = Missing(b, a);
            foreach (var s in onlyFile) stdout.WriteLine(Common.OneLine($"only in the file, line {s.Line}: {s.Text}"));
            foreach (var s in onlyLive) stdout.WriteLine(Common.OneLine($"only in the live text, line {s.Line}: {s.Text}"));
        }
        var counts = $"{found.Count} PROBLEM(S)" + (live != null
            ? $"; {onlyFile.Count} sentence(s) only in the file, {onlyLive.Count} only in the live text" : "");
        var ok = found.Count == 0 && onlyFile.Count == 0 && onlyLive.Count == 0;
        Log.Write($"description check: {counts}");
        stdout.WriteLine($"RESULT: {(ok ? "OK" : found.Count > 0 ? "PROBLEMS" : "DIFFERENT")} ({counts})");
        return ok ? ExitCodes.Ok : ExitCodes.Failed;
    }

    /// <summary>Reads a file with LF line ends; an exit code when it can't.</summary>
    static int? Read(string file, TextWriter stdout, out string text)
    {
        text = "";
        if (!File.Exists(file)) return Cannot(stdout, $"there is no file at {file}. Fix: give the file's path");
        try { text = File.ReadAllText(file).TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n'); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Cannot(stdout, $"{file} can't be read: {e.Message}");
        }
        return null;
    }

    internal static Format? Parse(string json, out string? error)
    {
        error = null;
        string? header = null, itemEnd = null;
        List<string> sections = new(), lines = new(), forbidden = new(), allowed = new();
        var listIntro = false;
        var stray = false;
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) { error = "the format must be a JSON object, { ... }"; return null; }
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                var v = p.Value;
                List<string>? list = p.Name switch { "sections" => sections, "lines" => lines, "forbidden" => forbidden, "allowed" => allowed, _ => null };
                if (list != null)
                {
                    if (v.ValueKind != JsonValueKind.Array || v.EnumerateArray().Any(x => x.ValueKind != JsonValueKind.String || x.GetString()!.Trim().Length == 0))
                    { error = $"\"{p.Name}\" must be a list of texts, none empty"; return null; }
                    list.AddRange(v.EnumerateArray().Select(x => p.Name is "sections" or "lines" ? x.GetString()!.Trim() : x.GetString()!));
                }
                else if (p.Name is "header" or "itemEnd")
                {
                    if (v.ValueKind != JsonValueKind.String || v.GetString()!.Trim().Length == 0) { error = $"\"{p.Name}\" must be a text, not empty"; return null; }
                    if (p.Name == "header") header = v.GetString()!.Trim(); else itemEnd = v.GetString()!;
                }
                else if (p.Name is "listIntro" or "strayBrackets")
                {
                    if (v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) { error = $"\"{p.Name}\" must be true or false"; return null; }
                    if (p.Name == "listIntro") listIntro = v.GetBoolean(); else stray = v.GetBoolean();
                }
                else
                {
                    error = $"unknown key \"{p.Name}\". The keys are header, sections, listIntro, itemEnd, lines, strayBrackets, forbidden and allowed";
                    return null;
                }
            }
        }
        catch (JsonException e) { error = $"it isn't valid JSON (line {e.LineNumber + 1})"; return null; }
        if (header != null && header.Split("{title}").Length != 2) { error = "\"header\" must hold {title} once, where a section's name goes"; return null; }
        if (sections.Count > 0 && header == null) { error = "\"sections\" needs \"header\", the form of a header line"; return null; }
        if (header != null && sections.Count == 0) { error = "\"header\" needs \"sections\", the names of the headers in order"; return null; }
        if (sections.Distinct(StringComparer.Ordinal).Count() != sections.Count) { error = "\"sections\" names a section twice"; return null; }
        if (sections.Count == 0 && !listIntro && itemEnd == null && lines.Count == 0 && !stray && forbidden.Count == 0)
        { error = "it asks for no check. Fix: set sections, listIntro, itemEnd, lines, strayBrackets or forbidden"; return null; }
        return new Format(header, sections, listIntro, itemEnd, lines, stray, forbidden, allowed);
    }

    internal static List<Finding> Check(string text, Format f)
    {
        var found = new List<Finding>();
        var raw = text.Split('\n');
        // what is inside [code] is shown as it is, so only the forbidden texts are looked for there
        var masked = CodeBlock.Replace(text, m => new string('\n', m.Value.Count(c => c == '\n')));
        var lines = masked.Split('\n');
        int LineOf(int at) => 1 + masked.AsSpan(0, at).Count('\n');

        // headers and section order
        var headers = new HashSet<int>();
        if (f.Sections.Count > 0)
        {
            var parts = f.Header!.Split("{title}");
            var form = new Regex("^" + Regex.Escape(parts[0]) + "(?<t>.+?)" + Regex.Escape(parts[1]) + "$", RegexOptions.IgnoreCase);
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            var last = -1;
            var inList = 0;
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                var depth = inList;
                foreach (Match t in ListTag.Matches(line))
                {
                    if (t.Value.StartsWith("[list", StringComparison.OrdinalIgnoreCase)) inList++;
                    else if (t.Value.Equals("[/list]", StringComparison.OrdinalIgnoreCase)) inList = Math.Max(inList - 1, 0);
                }
                var m = form.Match(line);
                var title = m.Groups["t"].Value.Trim();
                // "[b]Note:[/b] save [b]first[/b]" is text, though it starts and ends like the header [b]{title}[/b]
                var isHeader = m.Success && (f.Sections.Contains(title) || !Tag.IsMatch(title));
                var name = isHeader ? title : Visible(line);
                var index = f.Sections.ToList().IndexOf(name);
                if (!isHeader)
                {
                    if (index < 0 || depth > 0 || line.Contains("[*]", StringComparison.Ordinal)) continue;
                    found.Add(new(i + 1, $"the section \"{name}\" isn't in the header form. Fix: write it as {f.Header.Replace("{title}", name)}"));
                }
                headers.Add(i + 1);
                if (index < 0)
                    found.Add(new(i + 1, $"the header \"{name}\" isn't one of the format's sections. Fix: use a name from \"sections\", or add this one there"));
                else if (seen.TryGetValue(name, out var first))
                    found.Add(new(i + 1, $"the section \"{name}\" is there already, at line {first}. Fix: keep one"));
                else
                {
                    seen[name] = i + 1;
                    if (index < last)
                        found.Add(new(i + 1, $"the section \"{name}\" is out of order. Fix: move it before \"{f.Sections.Skip(index + 1).First(seen.ContainsKey)}\""));
                    else last = index;
                }
            }
            foreach (var s in f.Sections.Where(s => !seen.ContainsKey(s)))
                found.Add(new(0, $"the section \"{s}\" is missing. Fix: add {f.Header.Replace("{title}", s)}"));
        }

        // lists: nesting, the sentence before each, and how each item ends
        var open = new Stack<int>();
        var itemAt = -1;
        void EndItem(int until)
        {
            if (itemAt < 0 || f.ItemEnd == null) { itemAt = -1; return; }
            // a [code] block, picture or video at the item's end has no end mark, so the text before it is the item's end
            var item = Visible(Media.Replace(EmptyCode.Replace(masked[itemAt..until], "\0"), "\0"));
            var noText = item.Length > 0 && item.Trim('\0', ' ', '\n').Length == 0;
            item = item.TrimEnd('\0', ' ', '\n');
            var said = item.TrimEnd('"', '\'', '”', '’', ')', ' ');
            if (!noText && !(item.Length > 0 && f.ItemEnd.Contains(item[^1])) && !(said.Length > 0 && f.ItemEnd.Contains(said[^1])))
                found.Add(new(LineOf(itemAt), $"the list item \"{Short(item.Replace("\0", ""))}\" doesn't end with one of {f.ItemEnd}. Fix: end it with one"));
            itemAt = -1;
        }
        foreach (Match t in ListTag.Matches(masked))
        {
            EndItem(t.Index);
            var tag = t.Value.ToLowerInvariant();
            if (tag == "[*]") itemAt = t.Index + t.Length;
            else if (tag == "[/list]")
            {
                if (!open.TryPop(out _)) found.Add(new(LineOf(t.Index), "[/list] closes no list. Fix: remove it, or add the [list] it belongs to"));
            }
            else if (tag.StartsWith("[list", StringComparison.Ordinal))
            {
                if (open.Count > 0)
                    found.Add(new(LineOf(t.Index), "a [list] inside a list: Nexus shows the outer list's later items twice. Fix: close the outer list first and put these items in their own list after it"));
                else if (f.ListIntro) Intro(t.Index);
                open.Push(LineOf(t.Index));
            }
        }
        EndItem(masked.Length);
        foreach (var at in open) found.Add(new(at, "this [list] is never closed. Fix: add [/list]"));

        void Intro(int at)
        {
            var before = EndTags.Replace(masked[..at].TrimEnd(), "").TrimEnd();
            // a list right after another one goes on with it (sub-items get a list of their own, not a nested one)
            if (before.EndsWith("[/list]", StringComparison.OrdinalIgnoreCase)) return;
            var line = before[(before.LastIndexOf('\n') + 1)..];
            var said = Visible(line).TrimEnd('"', '\'', '”', '’', ')', ' ');
            if (said.Length > 0 && ".!?:".Contains(said[^1]) && !headers.Contains(LineOf(before.Length))) return;
            found.Add(new(LineOf(at), "there is no sentence before this list. Fix: add one that introduces it"));
        }

        foreach (var need in f.Lines.Where(need => !raw.Any(l => l.Trim() == need)))
            found.Add(new(0, $"a fixed line is missing: {need} Fix: add it, word for word, on a line of its own"));

        // all names at once, the longest first, each leaving a mark: no name breaks up another, and the text around one doesn't join
        var allowed = f.Allowed.Count == 0 ? null
            : new Regex(string.Join("|", f.Allowed.OrderByDescending(n => n.Length).Select(Regex.Escape)), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        string Without(string s) => allowed?.Replace(s, "\0") ?? s;
        for (var i = 0; i < raw.Length; i++)
        {
            var line = Without(raw[i]);
            foreach (var mark in f.Forbidden.Where(mark => line.Contains(mark, StringComparison.OrdinalIgnoreCase)))
                found.Add(new(i + 1, $"\"{mark}\" is forbidden. Fix: remove it, or name what holds it in \"allowed\""));
            if (f.StrayBrackets && Tag.Replace(Without(lines[i]), "").IndexOfAny(['[', ']']) >= 0)
                found.Add(new(i + 1, "a [ or ] that isn't a BBCode tag. Fix: use other marks, or name the bracketed word in \"allowed\""));
        }
        return found.OrderBy(x => x.Line == 0 ? int.MaxValue : x.Line).ToList();
    }

    static string Short(string s)
    {
        s = Regex.Replace(s, @"\s+", " ");
        return s.Length <= 60 ? s : "..." + s[^60..];
    }

    static readonly Regex Break = new(@"<br\s*/?>", RegexOptions.IgnoreCase);
    static readonly Regex Word = new(@"\S+");

    /// <summary>The text's sentences without BBCode tags and line breaks, each with the line it starts on. A sentence
    /// ends at a . ! ? or … before a space; a header or other text without one goes on into the next.</summary>
    internal static List<Sentence> Sentences(string text)
    {
        var plain = Media.Replace(text, m => InlineTag.IsMatch(m.Value) ? "" : " ");
        plain = Tag.Replace(plain, m => InlineTag.IsMatch(m.Value) ? "" : " ");
        plain = WebUtility.HtmlDecode(Break.Replace(plain, " "));
        var found = new List<Sentence>();
        var words = new StringBuilder();
        var line = 1;
        var counted = 0;
        var start = 1;
        foreach (Match w in Word.Matches(plain))
        {
            line += plain.AsSpan(counted, w.Index - counted).Count('\n');
            counted = w.Index;
            if (words.Length == 0) start = line;
            else words.Append(' ');
            words.Append(w.Value);
            var end = w.Value.TrimEnd('"', '\'', '”', '’', ')');
            if (end.Length > 0 && ".!?…".Contains(end[^1]))
            {
                found.Add(new(start, words.ToString()));
                words.Clear();
            }
        }
        if (words.Length > 0) found.Add(new(start, words.ToString()));
        return found;
    }

    /// <summary>The sentences of <paramref name="a"/> that <paramref name="b"/> doesn't have, counting repeats.</summary>
    static List<Sentence> Missing(List<Sentence> a, List<Sentence> b)
    {
        var have = b.GroupBy(s => s.Text, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var missing = new List<Sentence>();
        foreach (var s in a)
        {
            if (have.TryGetValue(s.Text, out var n) && n > 0) have[s.Text] = n - 1;
            else missing.Add(s);
        }
        return missing;
    }
}
