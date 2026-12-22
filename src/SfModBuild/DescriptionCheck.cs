// sf-mod-build description --check <description file> --format <format file> [--live <saved text>]: checks a Nexus
// Mods description (BBCode) against a house format the user writes in a JSON file, and compares its sentences with a
// copy of the live page's text that the user saved. Offline and read only: it writes no file.
// The format file's keys, all optional (but at least one check): "lines" (lines that must be there), "strayBrackets"
// (true: no [ or ] but BBCode tags), "forbidden" (text that may not appear), "allowed" (names that may, though they
// hold a bracket or a forbidden mark). A [list] inside a list is always a PROBLEM: Nexus shows the outer list's later
// items twice.
// Exit 0 nothing found, 1 a PROBLEM or a sentence in only one text, 2 bad input.
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SfModBuild;

internal static class DescriptionCheck
{
    internal sealed record Format(IReadOnlyList<string> Lines, bool StrayBrackets, IReadOnlyList<string> Forbidden,
        IReadOnlyList<string> Allowed);

    internal sealed record Finding(int Line, string Text);

    internal sealed record Sentence(int Line, string Text);

    static readonly Regex Tag = new(
        @"\[/?(?:b|i|u|s|url|color|size|font|list|center|left|right|quote|img|youtube|spoiler|heading|line|code)(?:=[^\[\]\n]*)?\]|\[/?\*\]",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex CodeBlock = new(@"(?<=\[code(?:=[^\[\]\n]*)?\]).*?(?=\[/code\])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline);
    static readonly Regex ListTag = new(@"\[list(?:=[^\[\]\n]*)?\]|\[/list\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // a picture or video: what its tags hold, on one line or more, is an address or ID, not text on the page
    static readonly Regex Media = new(@"\[(img|youtube)(?:=[^\[\]\n]*)?\][^\[\]]*\[/\1\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    // the tags that stay within a line; the page starts a new line at every other one
    static readonly Regex InlineTag = new(@"^\[/?(?:b|i|u|s|url|color|size|font|img)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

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
        try { text = File.ReadAllText(file, new UTF8Encoding(true, true)).TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n'); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Cannot(stdout, $"{file} can't be read: {e.Message}");
        }
        catch (DecoderFallbackException) { return Cannot(stdout, $"{file} isn't UTF-8 text. Fix: save it as UTF-8"); }
        return null;
    }

    internal static Format? Parse(string json, out string? error)
    {
        error = null;
        List<string> lines = new(), forbidden = new(), allowed = new();
        var stray = false;
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) { error = "the format must be a JSON object, { ... }"; return null; }
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                var v = p.Value;
                List<string>? list = p.Name switch { "lines" => lines, "forbidden" => forbidden, "allowed" => allowed, _ => null };
                if (list != null)
                {
                    if (v.ValueKind != JsonValueKind.Array || v.EnumerateArray().Any(x => x.ValueKind != JsonValueKind.String || x.GetString()!.Trim().Length == 0))
                    { error = $"\"{p.Name}\" must be a list of texts, none empty"; return null; }
                    list.AddRange(v.EnumerateArray().Select(x => p.Name == "lines" ? x.GetString()!.Trim() : x.GetString()!));
                }
                else if (p.Name == "strayBrackets")
                {
                    if (v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) { error = $"\"{p.Name}\" must be true or false"; return null; }
                    stray = v.GetBoolean();
                }
                else
                {
                    error = $"unknown key \"{p.Name}\". The keys are lines, strayBrackets, forbidden and allowed";
                    return null;
                }
            }
        }
        catch (JsonException e) { error = $"it isn't valid JSON (line {e.LineNumber + 1})"; return null; }
        if (lines.Count == 0 && !stray && forbidden.Count == 0)
        { error = "it asks for no check. Fix: set lines, strayBrackets or forbidden"; return null; }
        // Check takes the allowed names out first, so it would never find a forbidden text that holds one
        foreach (var text in forbidden)
            if (allowed.FirstOrDefault(name => text.Contains(name, StringComparison.OrdinalIgnoreCase)) is { } held)
            {
                error = $"the forbidden text \"{text}\" holds the allowed name \"{held}\", so it would never be found. Fix: take \"{held}\" out of allowed, or shorten the forbidden text to the part without it";
                return null;
            }
        return new Format(lines, stray, forbidden, allowed);
    }

    internal static List<Finding> Check(string text, Format f)
    {
        var found = new List<Finding>();
        var raw = text.Split('\n');
        // what is inside [code] is shown as it is, so only the forbidden texts are looked for there
        var masked = CodeBlock.Replace(text, m => new string('\n', m.Value.Count(c => c == '\n')));
        var lines = masked.Split('\n');
        int LineOf(int at) => 1 + masked.AsSpan(0, at).Count('\n');

        var open = new Stack<int>();
        foreach (Match t in ListTag.Matches(masked))
        {
            if (t.Value.StartsWith("[/", StringComparison.Ordinal))
            {
                if (!open.TryPop(out _)) found.Add(new(LineOf(t.Index), "[/list] closes no list. Fix: remove it, or add the [list] it belongs to"));
                continue;
            }
            if (open.Count > 0)
                found.Add(new(LineOf(t.Index), "a [list] inside a list: Nexus shows the outer list's later items twice. Fix: close the outer list first and put these items in their own list after it"));
            open.Push(LineOf(t.Index));
        }
        foreach (var at in open) found.Add(new(at, "this [list] is never closed. Fix: add [/list]"));

        foreach (var need in f.Lines.Where(need => !raw.Any(l => l.Contains(need, StringComparison.Ordinal))))
            found.Add(new(0, $"a fixed line is missing: {need} Fix: add it, word for word"));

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

    static readonly Regex Break = new(@"<br\s*/?>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex Word = new(@"\S+");

    /// <summary>The text's sentences without BBCode tags and line breaks, each with the line it starts on. A sentence
    /// ends at a . ! ? or … before a space; a header or other text without one goes on into the next.</summary>
    internal static List<Sentence> Sentences(string text)
    {
        // a picture's own line breaks stay, for the line numbers
        var plain = Media.Replace(text, m => (InlineTag.IsMatch(m.Value) ? "" : " ") + new string('\n', m.Value.Count(c => c == '\n')));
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
