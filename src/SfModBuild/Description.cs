// sf-mod-build description [sfmod.json] [--features <file>] [--out <file>]: turns the mod's FEATURES Markdown into plain
// text for the Creation Kit's Description box (a Creation's upload has no README, so its description must say what
// the README says). Headings become ALL CAPS lines, "- " bullets stay, links become "text (address)", and bold,
// italic and code marks go. The sections and sentences named in sfmod.json's creations section are left out, and the
// result must fit the box's 10,000 characters (counted as the box counts them: a line break is two). Written with
// CRLF line ends, UTF-8 without a BOM; the page fields (the title, the version, the short description) are listed.
// Exit 0 written (or printed), 1 longer than 10,000 characters (nothing written), 2 bad input (no FEATURES file, a
// drop that matches nothing, a project problem).
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SfModBuild;

internal static class Description
{
    /// <summary>The Creation Kit's Description box limit, in characters.</summary>
    public const int Limit = 10_000;

    public const string Usage =
        "usage: sf-mod-build description [sfmod.json] [--features <file>] [--out <file>] [--verbose] [--log <file>]\n" +
        "  writes the Creations description from the mod's FEATURES Markdown: plain text for the Creation Kit's\n" +
        "  Description box (ALL CAPS headings, \"- \" bullets, links as \"text (address)\", no Markdown marks), with the\n" +
        "  sections in creations.drop and the sentences in creations.dropSentences left out, CRLF line ends\n" +
        "  --features  the Markdown file (default: creations.features, else FEATURES-<name>.md, else FEATURES.md beside\n" +
        "              sfmod.json)\n" +
        "  --out       write the description to this file and list the page fields (title, version, short description);\n" +
        "              without it the description goes to stdout and the rest to stderr\n" +
        "  the \"# \" title, the \"Key: value\" lines under it and \"## Short description\" are page fields, not description;\n" +
        "  \"## Full description\" (or \"## Description\") gives its text without a heading\n" +
        "  exit codes: 0 written, 1 longer than the box's 10,000 characters (a line break counts as two; nothing written),\n" +
        "  2 bad input (no FEATURES file, a drop that matches nothing, a project problem)\n" +
        "\n" +
        "usage: sf-mod-build description --check <description file> --format <format file> [--live <saved text>]\n" +
        "  checks a Nexus Mods description (BBCode) against your house format, and writes nothing\n" +
        "  --format    a JSON file with any of: header (a header line with {title} in it), sections (the header names,\n" +
        "              in order), listIntro (true: a sentence before each list), itemEnd (the characters a list item\n" +
        "              may end with), lines (lines that must be there), strayBrackets (true: no [ or ] but tags),\n" +
        "              forbidden (text that may not appear), allowed (names that may, though they hold such a mark)\n" +
        "  a [list] inside a list is always a PROBLEM (Nexus shows the items after it twice)\n" +
        "  --live      the live page's text as you saved it; lists the sentences in only one of the two, ignoring line\n" +
        "              breaks and BBCode tags\n" +
        "  example: sf-mod-build description --check page.bbcode.txt --format format.json --live live.txt\n" +
        "  exit codes: 0 nothing found, 1 a PROBLEM or a sentence in only one text, 2 bad input";

    public static readonly ArgSpec Spec = new(new[] { "--features", "--out", "--check", "--format", "--live" }, Array.Empty<string>(), MaxPositionals: 1);

    /// <summary>What the FEATURES file gives: the description (LF line ends, no closing line break) and the page fields.</summary>
    public sealed record Result(string Text, string? Title, string? ShortDescription, IReadOnlyList<string> HeaderLines,
        IReadOnlyList<string> Dropped, IReadOnlyList<string> DroppedSentences, IReadOnlyList<string> Problems);

    /// <summary>Characters as the Description box counts them: each line break (CRLF) is two, a character above
    /// U+FFFF is one.</summary>
    public static int Count(string crlfText) => crlfText.EnumerateRunes().Count();

    static int Cannot(TextWriter stdout, string why)
    {
        stdout.WriteLine(Common.OneLine($"RESULT: CANNOT DESCRIBE ({why})."));
        return ExitCodes.BadInput;
    }

    /// <summary>Runs the command with the console's output in UTF-8, so the text on stdout (and the page fields on
    /// stderr) keep every character, whether they go to the screen, a file or a pipe; the console's own code page
    /// (437 on most Windows PCs) would turn a dash, curly quotes or an accented letter into another character. The
    /// code page is set back afterwards. A writer that isn't the console (the tests' writer) is used as it is.</summary>
    public static int WithUtf8Console(TextWriter stdout, Func<TextWriter, int> run)
    {
        if (!ReferenceEquals(stdout, Console.Out)) return run(stdout);
        stdout.Flush();
        var utf8 = new UTF8Encoding(false);
        Encoding? old = null;
        try { old = Console.OutputEncoding; Console.OutputEncoding = utf8; }
        catch (Exception e) when (e is IOException or PlatformNotSupportedException or ArgumentException)
        {
            Log.Write($"description: the console's output encoding can't be set ({e.Message}); writing UTF-8 to stdout directly");
            old = null;
        }
        if (old == null)
        {
            using var direct = new StreamWriter(Console.OpenStandardOutput(), utf8, 4096, leaveOpen: true);
            var code = run(direct);
            direct.Flush();
            return code;
        }
        try { return run(Console.Out); }
        finally
        {
            Console.Out.Flush();
            Console.Error.Flush();
            try { Console.OutputEncoding = old; }
            catch (Exception e) when (e is IOException or PlatformNotSupportedException or ArgumentException)
            {
                Log.Write($"description: the console's output encoding can't be set back ({e.Message})");
            }
        }
    }

    public static int Run(ParsedArgs p, TextWriter stdout)
    {
        if (p.Get("--check") != null || p.Get("--format") != null || p.Get("--live") != null)
            return DescriptionCheck.Run(p, stdout);
        // without --out, stdout carries the description only, so `description > file` never fills the file with a
        // PROBLEM or RESULT line; those and the page fields go to stderr
        var say = p.Get("--out") != null ? stdout : Console.Error;
        var project = Common.LoadProject(p, say, "CANNOT DESCRIBE");
        if (project == null) return ExitCodes.BadInput;
        string features;
        var defaulted = false;
        if (p.Get("--features") is { } given) features = Path.GetFullPath(given);
        else if (project.CreationsFeatures is { } fromProject) features = fromProject;
        else
        {
            defaulted = true;
            var named = Path.Combine(project.Folder, $"FEATURES-{project.Name}.md");
            features = File.Exists(named) ? named : Path.Combine(project.Folder, "FEATURES.md");
        }
        Log.Write($"features file: {features}");
        if (!File.Exists(features))
            return Cannot(say, defaulted
                ? $"there is no FEATURES-{project.Name}.md or FEATURES.md in {project.Folder}. Fix: write one, or name it with creations.features in sfmod.json or --features"
                : $"there is no file at {features}. Fix: give the FEATURES Markdown file's path");
        string? outFile = p.Get("--out") is { } o ? Path.GetFullPath(o) : null;
        if (outFile != null)
        {
            if (Directory.Exists(outFile)) return Cannot(say, $"--out {outFile} is a folder. Fix: give a file name, for example creations-description.txt");
            foreach (var keep in new[] { features, project.File })
                if (string.Equals(outFile, keep, StringComparison.OrdinalIgnoreCase))
                    return Cannot(say, $"--out {outFile} is the file the description is made from. Fix: give another file name");
        }
        string md;
        try { md = File.ReadAllText(features); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Cannot(say, $"{features} can't be read: {e.Message}");
        }

        var r = Make(md, project.CreationsDrop, project.CreationsDropSentences);
        var info = say;
        if (r.Problems.Count > 0)
        {
            foreach (var x in r.Problems) say.WriteLine(Common.OneLine($"PROBLEM: {x}"));
            return Cannot(say, $"{r.Problems.Count} PROBLEM(S) with creations in {project.File} and {features}");
        }
        info.WriteLine(Common.OneLine($"from: {features}"));
        info.WriteLine(Common.OneLine(r.Title != null ? $"title: {r.Title}" : $"title: none (the file has no \"# \" title line; the mod's name is {project.Name})"));
        info.WriteLine(Common.OneLine($"version: {project.Version}"));
        info.WriteLine(Common.OneLine(r.ShortDescription != null
            ? $"short description ({r.ShortDescription.EnumerateRunes().Count():N0} characters): {r.ShortDescription}"
            : "short description: none (the file has no \"## Short description\" section)"));
        foreach (var h in r.HeaderLines) info.WriteLine(Common.OneLine($"not in the description: {h}"));
        foreach (var d in r.Dropped) info.WriteLine(Common.OneLine($"left out: {d}"));
        foreach (var s in r.DroppedSentences) info.WriteLine(Common.OneLine($"sentence left out: {s}"));

        var crlf = r.Text.Replace("\n", "\r\n");
        var count = Count(crlf);
        Log.Write($"description: {count} characters");
        if (count > Limit)
        {
            say.WriteLine($"RESULT: TOO LONG ({count.ToString("N0", CultureInfo.InvariantCulture)} characters, a line break counted as two; the Creations description box takes {Limit.ToString("N0", CultureInfo.InvariantCulture)}, so {(count - Limit).ToString("N0", CultureInfo.InvariantCulture)} must go; nothing was written). Fix: name more sections in creations.drop or sentences in creations.dropSentences, or shorten the FEATURES file.");
            return ExitCodes.Failed;
        }
        var counted = $"{count.ToString("N0", CultureInfo.InvariantCulture)} characters of {Limit.ToString("N0", CultureInfo.InvariantCulture)}";
        if (outFile == null)
        {
            stdout.Write(crlf + "\r\n");
            Console.Error.WriteLine($"({counted}, a line break counted as two)");
            return ExitCodes.Ok;
        }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outFile)!);
            File.WriteAllText(outFile, crlf + "\r\n", new UTF8Encoding(false));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            stdout.WriteLine(Common.OneLine($"RESULT: FAILED (writing {outFile}: {e.Message})."));
            return ExitCodes.Failed;
        }
        stdout.WriteLine(Common.OneLine($"wrote {outFile} ({counted}, a line break counted as two; CRLF line ends)"));
        stdout.WriteLine("RESULT: OK");
        return ExitCodes.Ok;
    }

    // ---- Markdown to plain text ----

    static readonly Regex Heading = new(@"^ {0,3}(#{1,6})\s+(.*?)(?:\s+#+)?\s*$");
    static readonly Regex Fence = new(@"^\s*(```|~~~)");
    static readonly Regex ListItem = new(@"^(\s*)([-*+]|\d{1,9}[.)])\s+(.*)$");
    static readonly Regex Rule = new(@"^ {0,3}([-*_])(\s*\1){2,}\s*$");
    static readonly Regex TableSeparator = new(@"^\s*\|?\s*:?-+:?\s*(\|\s*:?-+:?\s*)*\|?\s*$");
    static readonly Regex HeaderLine = new(@"^[A-Z][A-Za-z0-9 ]{0,30}:\s+\S");
    static readonly Regex Comment = new(@"<!--.*?-->", RegexOptions.Singleline);

    sealed record Section(int Level, string Title, List<string> Lines);

    /// <summary>The description from the FEATURES text, with the drops applied; Problems lists each drop that matches nothing.</summary>
    public static Result Make(string markdown, IReadOnlyList<string> drop, IReadOnlyList<string> dropSentences)
    {
        var md = Comment.Replace(markdown.TrimStart('﻿').Replace("\r\n", "\n").Replace('\r', '\n'), "");
        // split into sections at headings outside code fences; text before the first heading is level 0
        var sections = new List<Section> { new(0, "", new List<string>()) };
        var inFence = false;
        foreach (var line in md.Split('\n'))
        {
            if (Fence.IsMatch(line)) inFence = !inFence;
            var h = inFence ? null : Heading.Match(line);
            if (h is { Success: true }) sections.Add(new(h.Groups[1].Length, h.Groups[2].Value.Trim(), new List<string>()));
            else sections[^1].Lines.Add(line);
        }

        string? title = null;
        var headerLines = new List<string>();
        if (sections.Count > 1 && sections[1].Level == 1 && sections[0].Lines.All(l => l.Trim().Length == 0))
        {
            title = Inline(sections[1].Title);
            // the first paragraph under the title, when every line of it is "Key: value", is page fields
            var lines = sections[1].Lines;
            var start = lines.FindIndex(l => l.Trim().Length > 0);
            if (start >= 0)
            {
                var end = lines.FindIndex(start, l => l.Trim().Length == 0);
                if (end < 0) end = lines.Count;
                var para = lines.GetRange(start, end - start);
                if (para.All(l => HeaderLine.IsMatch(l.Trim())))
                {
                    headerLines.AddRange(para.Select(l => l.Trim()));
                    lines.RemoveRange(start, end - start);
                }
            }
        }

        var wanted = drop.Select(d => d.Trim()).ToList();
        var matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? shortDescription = null;
        var parts = new List<string>();
        var droppedBelow = int.MaxValue; // inside a dropped section until a heading at this level or above
        for (var i = 0; i < sections.Count; i++)
        {
            var s = sections[i];
            var plainTitle = s.Level == 0 ? "" : Inline(s.Title);
            var hit = s.Level == 0 ? null : wanted.FirstOrDefault(w => string.Equals(w, plainTitle, StringComparison.OrdinalIgnoreCase) || string.Equals(w, s.Title, StringComparison.OrdinalIgnoreCase));
            if (s.Level > droppedBelow)
            {
                // a subheading under a dropped heading goes with it, and counts as matched when it is named too
                if (hit != null) matched.Add(hit);
                continue;
            }
            droppedBelow = int.MaxValue;
            if (hit != null)
            {
                matched.Add(hit);
                droppedBelow = s.Level;
                continue;
            }
            var body = string.Join("\n\n", Blocks(s.Lines));
            if (s.Level > 0 && string.Equals(plainTitle, "Short description", StringComparison.OrdinalIgnoreCase))
            {
                shortDescription = string.Join(" ", body.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()));
                continue;
            }
            var bare = s.Level == 0 || (i == 1 && title != null) ||
                (s.Level > 0 && (string.Equals(plainTitle, "Full description", StringComparison.OrdinalIgnoreCase) || string.Equals(plainTitle, "Description", StringComparison.OrdinalIgnoreCase)));
            if (bare)
            {
                if (body.Length > 0) parts.Add(body);
            }
            else parts.Add(body.Length > 0 ? plainTitle.ToUpperInvariant() + "\n\n" + body : plainTitle.ToUpperInvariant());
        }
        var problems = wanted.Where(w => !matched.Contains(w))
            .Select(w => $"creations.drop: no heading reads \"{w}\" (headings are matched whole, letter case aside).").ToList();

        var text = Regex.Replace(string.Join("\n\n", parts), @"\n{3,}", "\n\n").Trim('\n');
        var droppedSentences = new List<string>();
        foreach (var raw in dropSentences)
        {
            var s = raw.Trim();
            var n = CountOf(text, s);
            if (n != 1)
            {
                problems.Add($"creations.dropSentences: \"{s}\" is in the description {n} times, not once (give it as it reads in the plain text).");
                continue;
            }
            if (!WholeSentence(text, s))
            {
                problems.Add($"creations.dropSentences: \"{s}\" isn't a whole sentence (it must start where a sentence starts and end with its . ! or ? or at a line end; give the sentence as it reads in the plain text, and a whole list item with its marker, \"- \" or \"1. \").");
                continue;
            }
            // a whole line (a paragraph, a list item, a table row) goes with its indent and one line break, so the
            // blocks around it stay apart; a sentence inside a line goes with the space before it, or the space after
            // it when it starts the line
            var at = text.IndexOf(s, StringComparison.Ordinal);
            var end = at + s.Length;
            var lineStart = at == 0 ? 0 : text.LastIndexOf('\n', at - 1) + 1;
            if (text.AsSpan(lineStart, at - lineStart).Trim(' ').IsEmpty && (end == text.Length || text[end] == '\n'))
                text = end < text.Length ? text.Remove(lineStart, end + 1 - lineStart)
                    : text[..Math.Max(lineStart - 1, 0)];
            else if (at > 0 && text[at - 1] == ' ') text = text.Remove(at - 1, s.Length + 1);
            else text = text.Remove(at, s.Length + (end < text.Length && text[end] == ' ' ? 1 : 0));
            text = Regex.Replace(text, @"\n{3,}", "\n\n").Trim('\n');
            droppedSentences.Add(s);
        }
        return new Result(text, title, shortDescription, headerLines, wanted.Where(matched.Contains).ToList(), droppedSentences, problems);
    }

    static readonly Regex SentenceEnd = new(@"[.!?…:][""'”’)\]]*$");

    /// <summary>Whether the one place <paramref name="s"/> is in <paramref name="text"/> is a whole sentence: it
    /// starts the text, a line or the next sentence (after a . ! ? … or :), and it ends with its own . ! ? or …, or
    /// at a line end or the text's end.</summary>
    static bool WholeSentence(string text, string s)
    {
        var at = text.IndexOf(s, StringComparison.Ordinal);
        var end = at + s.Length;
        var before = text[..at].TrimEnd(' ');
        var starts = before.Length == 0 || before.EndsWith('\n') || (before.Length < at && SentenceEnd.IsMatch(before));
        var ends = end == text.Length || text[end] == '\n' || (text[end] == ' ' && SentenceEnd.IsMatch(s));
        return starts && ends;
    }

    static int CountOf(string text, string s)
    {
        if (s.Length == 0) return 0;
        var n = 0;
        for (var at = text.IndexOf(s, StringComparison.Ordinal); at >= 0; at = text.IndexOf(s, at + s.Length, StringComparison.Ordinal)) n++;
        return n;
    }

    /// <summary>A section's lines as plain-text blocks: paragraphs, lists, code and tables.</summary>
    static List<string> Blocks(List<string> lines)
    {
        var blocks = new List<string>();
        var i = 0;
        while (i < lines.Count)
        {
            var line = lines[i];
            if (line.Trim().Length == 0 || Rule.IsMatch(line)) { i++; continue; }
            if (Fence.IsMatch(line))
            {
                var indent = line.Length - line.TrimStart().Length;
                var body = new List<string>();
                for (i++; i < lines.Count && !Fence.IsMatch(lines[i]); i++)
                {
                    var l = lines[i];
                    var cut = Math.Min(indent, l.Length - l.TrimStart().Length);
                    body.Add(l[cut..].TrimEnd());
                }
                i++; // the closing fence
                if (body.Count > 0) blocks.Add(string.Join("\n", body));
                continue;
            }
            if (IndentedCode(line))
            {
                // indented code (4 spaces or a tab, not in a list or a paragraph): kept line by line, 4 columns
                // less, with its blank lines, until a line that isn't indented
                var body = new List<string>();
                for (; i < lines.Count && (IndentedCode(lines[i]) || lines[i].Trim().Length == 0); i++)
                {
                    var l = lines[i];
                    body.Add((l.StartsWith('\t') ? l[1..] : l.Length >= 4 ? l[4..] : "").TrimEnd());
                }
                while (body.Count > 0 && body[^1].Length == 0) body.RemoveAt(body.Count - 1);
                blocks.Add(string.Join("\n", body));
                continue;
            }
            if (line.TrimStart().StartsWith('|'))
            {
                var rows = new List<string>();
                for (; i < lines.Count && lines[i].TrimStart().StartsWith('|'); i++)
                    if (!TableSeparator.IsMatch(lines[i])) rows.Add(Inline(lines[i].Trim()));
                blocks.Add(string.Join("\n", rows));
                continue;
            }
            if (ListItem.Match(line) is { Success: true } first && first.Groups[1].Length < 2)
            {
                // items as [marker, text, sub-items as (marker, text)]
                var items = new List<(string Mark, string Text, List<(string Mark, string Text)> Subs)>();
                static bool Indented(string l) => l.StartsWith("  ", StringComparison.Ordinal) || l.StartsWith('\t');
                while (i < lines.Count && !Fence.IsMatch(lines[i]))
                {
                    if (lines[i].Trim().Length == 0)
                    {
                        // a blank line inside the list: the list goes on when the next text is an item or is
                        // indented under one (a loose list, or an item's second paragraph)
                        var next = i;
                        while (next < lines.Count && lines[next].Trim().Length == 0) next++;
                        if (next < lines.Count && !Fence.IsMatch(lines[next]) && (ListItem.IsMatch(lines[next]) || Indented(lines[next])))
                        {
                            i = next;
                            continue;
                        }
                        break;
                    }
                    var m = ListItem.Match(lines[i]);
                    if (m.Success && m.Groups[1].Length < 2) items.Add((Mark(m.Groups[2].Value), m.Groups[3].Value.Trim(), new()));
                    else if (m.Success) items[^1].Subs.Add((Mark(m.Groups[2].Value), m.Groups[3].Value.Trim()));
                    else if (Indented(lines[i]) || !(Rule.IsMatch(lines[i]) || lines[i].TrimStart().StartsWith('|') || lines[i].TrimStart().StartsWith('>')))
                    {
                        // an indented line, or a lazy one at the left edge, goes on with the item above it
                        var subs = items[^1].Subs;
                        if (subs.Count > 0) subs[^1] = (subs[^1].Mark, subs[^1].Text + " " + lines[i].Trim());
                        else items[^1] = (items[^1].Mark, items[^1].Text + " " + lines[i].Trim(), subs);
                    }
                    else break;
                    i++;
                }
                var rows = new List<string>();
                foreach (var (mark, text, subs) in items)
                {
                    rows.Add($"{mark} {Inline(text)}");
                    rows.AddRange(subs.Select(s => $"   {s.Mark} {Inline(s.Text)}"));
                }
                blocks.Add(string.Join("\n", rows));
                continue;
            }
            var para = new List<string>();
            while (i < lines.Count && lines[i].Trim().Length > 0 && !Fence.IsMatch(lines[i]) && !Rule.IsMatch(lines[i])
                   && !lines[i].TrimStart().StartsWith('|') && !(ListItem.Match(lines[i]) is { Success: true } li && li.Groups[1].Length < 2))
            {
                var l = lines[i].Trim();
                if (l.StartsWith('>')) l = l.TrimStart('>').Trim();
                if (l.Length > 0) para.Add(l);
                i++;
            }
            if (para.Count > 0) blocks.Add(Inline(string.Join(" ", para), "\n\n"));
        }
        return blocks;
    }

    /// <summary>A line of indented code: 4 spaces or a tab before some text.</summary>
    static bool IndentedCode(string line) =>
        (line.StartsWith("    ", StringComparison.Ordinal) || line.StartsWith('\t')) && line.Trim().Length > 0;

    static string Mark(string marker) => char.IsDigit(marker[0]) ? marker.TrimEnd('.', ')') + "." : "-";

    static readonly Regex CodeSpan = new(@"`+([^`]+?)`+");
    static readonly Regex Escaped = new(@"\\([\\`*_{}\[\]()#+\-.!|>~])");
    static readonly Regex AutoLink = new(@"<(https?://[^>\s]+)>");
    static readonly Regex Image = new(@"!\[([^\]]*)\]\([^)\s]*(?:\s+""[^""]*"")?\)");
    static readonly Regex BareUrl = new(@"(?<![(\[\w/])(https?://[^\s)\]]*[^\s)\].,;:!?])");
    static readonly Regex Link = new(@"\[([^\]]+)\]\(([^)\s]+)(?:\s+""[^""]*"")?\)([.,]?)");
    static readonly Regex Bold = new(@"\*\*(.+?)\*\*|__(.+?)__");
    static readonly Regex Strike = new(@"~~(.+?)~~");
    static readonly Regex StarItalic = new(@"(?<![\w*])\*(?!\s)([^*\n]+?)(?<!\s)\*(?![\w*])");
    static readonly Regex UnderscoreItalic = new(@"(?<![\w_])_(?!\s)([^_\n]+?)(?<!\s)_(?![\w_])");

    /// <summary>One line of Markdown as plain text. A link becomes "text (address)", or the address alone when the text
    /// is the address, or "text at address" where parentheses would double up; a link to anything but http(s) keeps
    /// only its text. An address never gets a period or comma right after it (it would join the address when clicked):
    /// the mark goes, and a sentence break after it becomes paraBreak.</summary>
    public static string Inline(string t, string paraBreak = " ")
    {
        var keep = new List<string>();
        string Stash(string s) { keep.Add(s); return $"\u0000{keep.Count - 1}\u0000"; }
        t = CodeSpan.Replace(t, m => Stash(m.Groups[1].Value.Trim()));
        t = Escaped.Replace(t, m => Stash(m.Groups[1].Value));
        t = AutoLink.Replace(t, "$1");
        t = Image.Replace(t, "$1");
        t = BareUrl.Replace(t, m => "[" + Regex.Replace(m.Groups[1].Value, "^https?://", "").TrimEnd('/') + "](" + m.Groups[1].Value + ")");
        t = Link.Replace(t, m =>
        {
            string text = m.Groups[1].Value, url = m.Groups[2].Value, punct = m.Groups[3].Value;
            if (!Regex.IsMatch(url, "^https?://", RegexOptions.IgnoreCase)) return text + punct;
            var after = m.Index + m.Length;
            var end = url + (punct == "." && after < m.Result("$_").Length && char.IsWhiteSpace(m.Result("$_")[after]) ? "\u0002" : "");
            if (!SameAddress(text, url))
            {
                var before = m.Result("$`");
                return text.TrimEnd().EndsWith(')') || before.Count(c => c == '(') > before.Count(c => c == ')')
                    ? $"{text} at {end}" : $"{text} ({url}){punct}";
            }
            return end;
        });
        t = Regex.Replace(t, @"\u0002\s+", paraBreak).Replace("\u0002", "");
        t = Bold.Replace(t, m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
        t = Strike.Replace(t, "$1");
        t = StarItalic.Replace(t, "$1");
        t = UnderscoreItalic.Replace(t, "$1");
        return Regex.Replace(t, @"\u0000(\d+)\u0000", m => keep[int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)]);
    }

    static bool SameAddress(string text, string url)
    {
        static string Norm(string s) => Regex.Replace(s.Trim(), "^https?://", "", RegexOptions.IgnoreCase).TrimEnd('/').ToLowerInvariant();
        return Norm(text) == Norm(url);
    }
}
