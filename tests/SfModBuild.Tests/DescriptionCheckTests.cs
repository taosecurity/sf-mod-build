using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace SfModBuild.Tests;

/// <summary>0.11.0: sf-mod-build description --check tests a Nexus description against a format file the user writes,
/// and --live lists the sentences that only one of the description and the live page's saved text has. Every mod,
/// format and text here is made up.</summary>
public class DescriptionCheckTests
{
    const string Format = """
        // a made-up house format
        {
          "lines": ["Made with [b]Toast Tools[/b]."],
          "strayBrackets": true,
          "forbidden": ["`", "SecretProject"],
          "allowed": ["[TOAST]"],
        }
        """;

    const string Good = """
        [size=4][b]About[/b][/size]
        A made-up toaster that talks. Its log lines start with [TOAST].
        [size=4][b]Features[/b][/size]
        The toaster does these things.
        [list]
        [*][b]It talks.[/b] It says "toast."
        [*]It hums (quietly).
        [/list]
        [list]
        [*]It also waits.[/*]
        [/list]
        Add these lines to the file.
        [code]
        [Kitchen]
        x=1
        [/code]
        [size=4][b]Credits[/b][/size]
        Made with [b]Toast Tools[/b].
        """;

    static int RunCheck(out string output, string description, string format = Format, string? live = null)
    {
        using var t = new TempDir();
        var args = new List<string> { "description", "--check", t.File("page.bbcode.txt", description), "--format", t.File("format.json", format) };
        if (live != null) args.AddRange(["--live", t.File("live.txt", live)]);
        var sw = new StringWriter();
        var code = App.Run(args.ToArray(), new FakeHostEnv(), sw);
        output = sw.ToString();
        return code;
    }

    /// <summary>One change to the good text gives exactly the expected PROBLEM rows, and the result line counts them.</summary>
    static void Finds(string old, string @new, params string[] rows)
    {
        var good = Good.Replace("\r\n", "\n");
        old = old.Replace("\r\n", "\n");
        Assert.Contains(old, good);
        var code = RunCheck(out var output, good.Replace(old, @new));
        var problems = output.Split('\n').Where(l => l.StartsWith("PROBLEM:")).Select(l => l.TrimEnd()).ToList();
        Assert.True(problems.Count == rows.Length, output);
        for (var i = 0; i < rows.Length; i++) Assert.Contains(rows[i], problems[i]);
        Assert.Contains($"RESULT: PROBLEMS ({rows.Length} PROBLEM(S))", output);
        Assert.Equal(1, code);
    }

    [Fact]
    public void A_text_in_the_format_passes()
    {
        var code = RunCheck(out var output, Good);
        Assert.True(code == 0, output);
        Assert.Contains("RESULT: OK (0 PROBLEM(S))", output);
    }

    [Fact]
    public void A_nested_list_is_a_problem() =>
        Finds("[*]It hums (quietly).", "[*]It hums.\n[list]\n[*]Softly.\n[/list]", "line 8: a [list] inside a list");

    [Fact]
    public void An_unclosed_list_is_a_problem() =>
        Finds("[*]It also waits.[/*]\n[/list]\n", "[*]It also waits.[/*]\n", "line 9: this [list] is never closed");

    [Fact]
    public void A_missing_fixed_line_is_a_problem() =>
        Finds("Made with [b]Toast Tools[/b].", "Made with Toast Tools.", "a fixed line is missing: Made with [b]Toast Tools[/b].");

    /// <summary>The editor's source, as the site gives it, ends each line with a &lt;br /&gt;.</summary>
    [Theory]
    [InlineData("<br />\n")]
    [InlineData("<br />")]
    public void The_editors_source_passes_like_the_file_it_came_from(string lineEnd)
    {
        var code = RunCheck(out var output, Good.Replace("\r\n", "\n").Replace("\n", lineEnd) + lineEnd, live: Good);
        Assert.True(code == 0, output);
    }

    [Fact]
    public void A_closing_list_mark_without_a_list_is_a_problem() =>
        Finds("Add these lines", "[/list]\nAdd these lines", "line 12: [/list] closes no list");

    [Fact]
    public void A_stray_bracket_is_a_problem() =>
        Finds("talks. Its", "talks [sic]. Its", "line 2: a [ or ] that isn't a BBCode tag");

    [Fact]
    public void A_forbidden_text_is_found_whatever_its_case_and_in_code() =>
        Finds("x=1", "x=secretproject", "line 15: \"SecretProject\" is forbidden");

    [Fact]
    public void A_backtick_is_a_problem() =>
        Finds("that talks.", "that `talks`.", "line 2: \"`\" is forbidden");

    [Fact]
    public void Live_text_differences_are_listed_both_ways_and_count()
    {
        // the live copy: no tags, other line breaks, <br /> and [/*] as the site writes them, one sentence changed
        var live = "About<br />A made-up toaster that talks.<br />Its log lines start with [TOAST]. Features The toaster\n" +
            "does these things.[list][*]It talks. It says &quot;toast.&quot;[/*][*]It sings (quietly).[/*][/list]\n" +
            "It also waits. Add these lines to the file. [Kitchen] x=1 Credits Made with Toast Tools.";
        var code = RunCheck(out var output, Good, live: live);
        Assert.Contains("only in the file, line 7: It hums (quietly).", output);
        Assert.Contains("only in the live text, line 2: It sings (quietly).", output);
        Assert.Equal(2, output.Split('\n').Count(l => l.StartsWith("only in")));
        Assert.Contains("RESULT: DIFFERENT (0 PROBLEM(S); 1 sentence(s) only in the file, 1 only in the live text)", output);
        Assert.Equal(1, code);
    }

    [Fact]
    public void An_image_on_several_lines_does_not_move_the_line_numbers()
    {
        RunCheck(out var output, "It talks.\n[img]\nhttps://x.example/a.png\n[/img]\nIt hums.", live: "It talks.");
        Assert.Contains("only in the file, line 5: It hums.", output);
    }

    [Fact]
    public void The_same_words_with_other_line_breaks_are_the_same()
    {
        var code = RunCheck(out var output, Good, live: Good.Replace("\n", " \n\n "));
        Assert.True(code == 0, output);
        Assert.Contains("0 sentence(s) only in the file, 0 only in the live text", output);
    }

    [Theory]
    [InlineData("{ \"itemEnds\": \".\" }", "unknown key \"itemEnds\"")]
    [InlineData("{ \"strayBrackets\": \"yes\" }", "\"strayBrackets\" must be true or false")]
    [InlineData("{ \"itemEnd\": \".\" }", "unknown key \"itemEnd\". The keys are lines, strayBrackets, forbidden and allowed")]
    [InlineData("{ }", "it asks for no check")]
    [InlineData("{ \"lines\": [", "it isn't valid JSON")]
    public void A_wrong_format_file_is_refused(string format, string says)
    {
        var code = RunCheck(out var output, Good, format);
        Assert.Equal(2, code);
        Assert.Contains("RESULT: CANNOT CHECK", output);
        Assert.Contains("format.json", output);
        Assert.Contains(says, output);
    }

    [Theory]
    [InlineData("--check no-such-file.txt --format {f}", "there is no file at")]
    [InlineData("--check {d}", "add --format")]
    [InlineData("--format {f}", "go with --check")]
    [InlineData("--check {d} --format {f} --out {d}", "takes no sfmod.json, --features or --out")]
    public void Wrong_options_are_refused_and_nothing_is_written(string line, string says)
    {
        using var t = new TempDir();
        var page = t.File("page.bbcode.txt", Good);
        var format = t.File("format.json", Format);
        var args = line.Split(' ').Select(a => a.Replace("{d}", page).Replace("{f}", format)).Prepend("description").ToArray();
        var sw = new StringWriter();
        Assert.Equal(2, App.Run(args, new FakeHostEnv(), sw));
        Assert.Contains(says, sw.ToString());
        Assert.Equal(Good, File.ReadAllText(page));
    }

    [Fact]
    public void Control_characters_in_the_text_are_printed_as_codes()
    {
        RunCheck(out var output, "A bell\a\u001b[2J", live: "It hums.");
        Assert.DoesNotContain("\u001b", output, StringComparison.Ordinal);
        Assert.Contains("\\u001b", output);
    }

    [Fact]
    public void A_code_block_with_a_language_is_a_code_block()
    {
        var code = RunCheck(out var output, "[list]\n[*]Type this. [code=ini]\n[Kitchen]\nx=1\n[/code]\n[/list]",
            "{ \"strayBrackets\": true }");
        Assert.True(code == 0, output);
    }

    [Theory]
    [InlineData("\"TOAST\", \"[TOAST]\"", "Its lines start with [TOAST] or TOAST.")]
    [InlineData("\"[TOAST]\", \"TOAST\"", "Its lines start with [toast].")]
    [InlineData("\"x\"", "A -x- mark.")]
    public void Every_allowed_name_is_allowed_whatever_the_others_are(string allowed, string text)
    {
        var code = RunCheck(out var output, text, $"{{ \"strayBrackets\": true, \"forbidden\": [\"--\"], \"allowed\": [{allowed}] }}");
        Assert.True(code == 0, output);
    }

    [Theory]
    [InlineData("[quote]Great mod.[/quote]Thanks for reading.", "Great mod.\nThanks for reading.")]
    [InlineData("[center]It talks.[/center]It hums.[line]It waits.", "It talks.\nIt hums.\nIt waits.")]
    [InlineData("[heading]About[/heading]It talks.", "About\nIt talks.")]
    [InlineData("[youtube]abc123XYZ[/youtube]\nThe toaster talks.", "The toaster talks.")]
    [InlineData("It talks.\n[img]\nhttps://x.example/a.png\n[/img]\nIt hums.", "It talks.\nIt hums.")]
    [InlineData("It [b]ta[/b]lks to [url=https://x.example]you[/url].", "It talks to you.")]
    public void Live_text_is_compared_as_the_page_shows_it(string text, string live)
    {
        var code = RunCheck(out var output, text, "{ \"strayBrackets\": true }", live);
        Assert.True(code == 0, output);
    }

    /// <summary>On a PC set to Turkish, "i" doesn't match "I" without CultureInvariant, so [LIST] was no tag. A pattern
    /// keeps the culture it was made in, so the test looks at the options.</summary>
    [Fact]
    public void Tags_in_capitals_are_read_the_same_in_every_language()
    {
        var patterns = typeof(DescriptionCheck).GetFields(BindingFlags.Static | BindingFlags.NonPublic)
            .Where(f => f.FieldType == typeof(Regex)).Select(f => (f.Name, ((Regex)f.GetValue(null)!).Options)).ToList();
        Assert.Contains(patterns, p => p.Name == "Tag");
        Assert.All(patterns, p => Assert.True(!p.Options.HasFlag(RegexOptions.IgnoreCase) || p.Options.HasFlag(RegexOptions.CultureInvariant), p.Name));
    }

    /// <summary>A file in an older editor's Windows-1252 can't be read right, so it is refused, not checked without its marks.</summary>
    [Theory]
    [InlineData("page.bbcode.txt")]
    [InlineData("format.json")]
    [InlineData("live.txt")]
    public void A_file_that_is_not_utf8_is_refused(string ansi)
    {
        var code = RunSaved(out var output, f => f == ansi ? Encoding.Latin1 : new UTF8Encoding(false));
        Assert.True(code == 2, output);
        Assert.Contains($"{ansi} isn't UTF-8 text. Fix: save it as UTF-8", output);
        Assert.Contains("RESULT: CANNOT CHECK", output);
    }

    [Fact]
    public void Text_marked_as_utf8_or_utf16_is_read()
    {
        foreach (var marked in new[] { Encoding.UTF8, Encoding.Unicode })
        {
            var code = RunSaved(out var output, _ => marked);
            Assert.True(code == 1, output);
            Assert.Contains("line 1: \"\u00a7\" is forbidden", output);
            Assert.Contains("0 sentence(s) only in the file, 0 only in the live text", output);
        }
    }

    static int RunSaved(out string output, Func<string, Encoding> encoding)
    {
        using var t = new TempDir();
        string Save(string name, string text)
        {
            var file = t.File(name);
            File.WriteAllText(file, text, encoding(name));
            return file;
        }
        var sw = new StringWriter();
        var code = App.Run(["description", "--check", Save("page.bbcode.txt", "It talks \u00a7 loudly."),
            "--format", Save("format.json", "{ \"forbidden\": [\"\u00a7\"] }"), "--live", Save("live.txt", "It talks \u00a7 loudly.")], new FakeHostEnv(), sw);
        output = sw.ToString();
        return code;
    }

    /// <summary>The allowed names are taken out before the forbidden texts are looked for, so a forbidden text that holds
    /// one would never be found.</summary>
    [Theory]
    [InlineData("[TOAST] internal", "[toast]")]
    [InlineData("SecretProject", "Secret")]
    [InlineData("SecretProject", "secretproject")]
    public void A_forbidden_text_that_holds_an_allowed_name_is_refused(string forbidden, string allowed)
    {
        var code = RunCheck(out var output, $"It says {forbidden} here.", $"{{ \"forbidden\": [\"--\", \"{forbidden}\"], \"allowed\": [\"Kitchen\", \"{allowed}\"] }}");
        Assert.True(code == 2, output);
        Assert.Contains("RESULT: CANNOT CHECK", output);
        Assert.Contains("format.json", output);
        Assert.Contains($"the forbidden text \"{forbidden}\" holds the allowed name \"{allowed}\"", output);
    }

    [Fact]
    public void An_allowed_name_may_hold_a_forbidden_text()
    {
        const string format = "{ \"forbidden\": [\"Toast\"], \"allowed\": [\"[TOAST]\"] }";
        Assert.Equal(0, RunCheck(out _, "Its lines start with [toast].", format));
        Assert.Equal(1, RunCheck(out var output, "Its lines start with [toast]. Toast!", format));
        Assert.Contains("line 1: \"Toast\" is forbidden", output);
    }
}
