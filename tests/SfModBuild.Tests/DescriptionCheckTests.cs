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
          "header": "[size=4][b]{title}[/b][/size]",
          "sections": ["About", "Features", "Credits"],
          "listIntro": true,
          "itemEnd": ".!?",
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
    public void A_missing_section_is_named() =>
        Finds("[size=4][b]About[/b][/size]\n", "", "the section \"About\" is missing. Fix: add [size=4][b]About[/b][/size]");

    [Fact]
    public void A_section_out_of_order_names_its_line() =>
        Finds("[size=4][b]About[/b][/size]\n", "[size=4][b]Credits[/b][/size]\n[size=4][b]About[/b][/size]\n",
            "line 2: the section \"About\" is out of order. Fix: move it before \"Credits\"",
            "line 4: the section \"Features\" is out of order. Fix: move it before \"Credits\"",
            "line 18: the section \"Credits\" is there already, at line 1.");

    [Fact]
    public void A_header_in_another_form_is_a_problem() =>
        Finds("[size=4][b]Credits[/b][/size]", "[b]Credits[/b]", "line 17: the section \"Credits\" isn't in the header form");

    [Fact]
    public void A_misspelled_header_is_a_missing_section() =>
        Finds("[size=4][b]Credits[/b][/size]", "[size=4][b]Credit[/b][/size]",
            "the section \"Credits\" is missing. Fix: add [size=4][b]Credits[/b][/size]");

    [Fact]
    public void A_list_with_no_sentence_before_it_is_a_problem() =>
        Finds("The toaster does these things.\n", "", "line 4: there is no sentence before this list");

    [Fact]
    public void An_item_without_its_end_is_a_problem() =>
        Finds("[*]It hums (quietly).", "[*]It hums (quietly)", "line 7: the list item \"It hums (quietly)\" doesn't end with one of .!?");

    [Theory]
    [InlineData("[*]It hums (quietly)", ".!?)")]              // an end the format allows, though it closes a bracket
    [InlineData("[*]It says \"hum\"", ".\\\"")]
    [InlineData("[*]Type [code]hum[/code] in the console.", ".")]
    [InlineData("[*]Type this. [code]hum[/code]", ".")]        // a block at the end shows as it is: the text before it counts
    [InlineData("[*]Type this.\n[code]\nhum\n[/code]\n[code]x[/code]", ".")]
    [InlineData("[*][code]hum[/code]", ".")]
    public void An_item_with_a_right_end_passes(string item, string ends)
    {
        var code = RunCheck(out var output, $"[list]\n{item}\n[/list]", $"{{ \"itemEnd\": \"{ends}\" }}");
        Assert.True(code == 0, output);
    }

    [Theory]
    [InlineData("[*]Do this. [code]x[/code] then that", "Do this.  then that")]
    [InlineData("[*]Type this: [code]hum[/code]", "Type this:")]
    public void An_item_with_code_and_a_wrong_end_is_a_problem(string item, string shown)
    {
        var code = RunCheck(out var output, $"[list]\n{item}\n[/list]", "{ \"itemEnd\": \".\" }");
        Assert.Equal(1, code);
        Assert.Contains($"PROBLEM: line 2: the list item \"{shown.Replace("  ", " ")}\" doesn't end with one of .", output);
        Assert.Contains("RESULT: PROBLEMS (1 PROBLEM(S))", output);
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
    public void The_same_words_with_other_line_breaks_are_the_same()
    {
        var code = RunCheck(out var output, Good, live: Good.Replace("\n", " \n\n "));
        Assert.True(code == 0, output);
        Assert.Contains("0 sentence(s) only in the file, 0 only in the live text", output);
    }

    [Theory]
    [InlineData("{ \"listIntros\": true }", "unknown key \"listIntros\"")]
    [InlineData("{ \"listIntro\": \"yes\" }", "\"listIntro\" must be true or false")]
    [InlineData("{ \"sections\": [\"About\"] }", "\"sections\" needs \"header\"")]
    [InlineData("{ \"header\": \"==\", \"strayBrackets\": true }", "must hold {title} once")]
    [InlineData("{ \"header\": \"[b]{title}[/b]\", \"listIntro\": true }", "\"header\" needs \"sections\"")]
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
        RunCheck(out var output, "[list]\n[*]A bell\a\u001b[2J\n[/list]", "{ \"itemEnd\": \".\" }");
        Assert.DoesNotContain("\u001b", output, StringComparison.Ordinal);
        Assert.Contains("\\u001b", output);
    }

    [Theory]
    [InlineData("[*]It glows. [img]https://x.example/a.png[/img]")]
    [InlineData("[*]It glows.\n[youtube]abc123XYZ[/youtube]")]
    [InlineData("[*][img]https://x.example/a.png[/img]")]
    public void An_item_that_ends_in_an_image_or_video_is_judged_by_its_text(string item)
    {
        var code = RunCheck(out var output, $"[list]\n{item}\n[/list]", "{ \"itemEnd\": \".\" }");
        Assert.True(code == 0, output);
        code = RunCheck(out output, "[list]\n[*]It glows [img]https://x.example/a.[/img]\n[/list]", "{ \"itemEnd\": \".\" }");
        Assert.Equal(1, code);
        Assert.Contains("the list item \"It glows\" doesn't end with one of .", output);
    }

    [Theory]
    [InlineData("It does this: [img]https://x.example/a.png[/img]\n[list]", true)]
    [InlineData("It does this:\n[img]https://x.example/a.png[/img]\n[list]", true)]
    [InlineData("It does this:\n\n[center][url=https://x.example][img=200x100]https://x.example/a.png[/img][/url]\n[youtube]abc123XYZ[/youtube][/center]\n[list]", true)]
    [InlineData("It does this:\n[spoiler]\n[list]", true)]
    [InlineData("[img]https://x.example/a.png[/img]\n[list]", false)]
    [InlineData("Features\n[img]https://x.example/a.png[/img]\n[list]", false)]
    public void An_image_video_or_spoiler_between_the_sentence_and_the_list_is_passed_over(string before, bool ok)
    {
        var code = RunCheck(out var output, $"{before}\n[*]Glow\n[/list]", "{ \"listIntro\": true }");
        Assert.True(code == (ok ? 0 : 1), output);
        Assert.Contains(ok ? "RESULT: OK" : "RESULT: PROBLEMS (1 PROBLEM(S))", output);
    }

    /// <summary>A tag on a line of its own, as editors write them, isn't the text before the list.</summary>
    [Theory]
    [InlineData("[size=3]It does this:\n[/size]\n[list]", true)]
    [InlineData("[center][b]It does this:\n[/b]\n\n[/center]\n[list]", true)]
    [InlineData("It does this:\n[size=3]\n[list]", true)]
    [InlineData("It does this:\n[size=3][list]", true)]
    [InlineData("[size=3][list]\n[*]Hum\n[/list]\n[/size]\n[list]", false)]   // one PROBLEM, for the first list only
    [InlineData("[size=3]Features\n[/size]\n[list]", false)]
    [InlineData("[size=3]\n[/size]\n[list]", false)]
    public void A_tag_on_its_own_line_before_a_list_is_passed_over(string before, bool ok)
    {
        var code = RunCheck(out var output, $"{before}\n[*]Glow\n[/list]", "{ \"listIntro\": true }");
        Assert.True(code == (ok ? 0 : 1), output);
        Assert.Contains(ok ? "RESULT: OK" : "RESULT: PROBLEMS (1 PROBLEM(S))", output);
    }

    [Fact]
    public void A_header_with_its_closing_tag_on_the_next_line_is_still_no_sentence()
    {
        var code = RunCheck(out var output, "[b]Why?[/b]\n[size=3]\n[list]\n[*]Glow\n[/list]",
            "{ \"header\": \"[b]{title}[/b]\", \"sections\": [\"Why?\"], \"listIntro\": true }");
        Assert.Equal(1, code);
        Assert.Contains("line 3: there is no sentence before this list", output);
    }

    [Fact]
    public void A_code_block_with_a_language_is_a_code_block()
    {
        var code = RunCheck(out var output, "[list]\n[*]Type this. [code=ini]\n[Kitchen]\nx=1\n[/code]\n[/list]",
            "{ \"strayBrackets\": true, \"itemEnd\": \".\" }");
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
    [InlineData("[b]Note:[/b] back up your save [b]first[/b]")]
    [InlineData("[b]Back up your save first.[/b]")]
    [InlineData("[b]It does these things:[/b]\n[list]\n[*]\n[b]Fast mode[/b]\nIt runs fast.\n[/list]")]
    public void A_line_in_the_header_form_that_names_no_section_is_text(string text)
    {
        var code = RunCheck(out var output, "[b]About[/b]\n" + text,
            "{ \"header\": \"[b]{title}[/b]\", \"sections\": [\"About\"], \"listIntro\": true, \"itemEnd\": \".\" }");
        Assert.True(code == 0, output);
    }

    [Fact]
    public void A_section_name_may_have_a_tag_in_it()
    {
        var code = RunCheck(out var output, "[b]About [i]it[/i][/b]", "{ \"header\": \"[b]{title}[/b]\", \"sections\": [\"About [i]it[/i]\"] }");
        Assert.True(code == 0, output);
    }

    [Theory]
    [InlineData("[quote]Great mod.[/quote]Thanks for reading.", "Great mod.\nThanks for reading.")]
    [InlineData("[center]It talks.[/center]It hums.[line]It waits.", "It talks.\nIt hums.\nIt waits.")]
    [InlineData("[heading]About[/heading]It talks.", "About\nIt talks.")]
    [InlineData("[youtube]abc123XYZ[/youtube]\nThe toaster talks.", "The toaster talks.")]
    [InlineData("It [b]ta[/b]lks to [url=https://x.example]you[/url].", "It talks to you.")]
    public void Live_text_is_compared_as_the_page_shows_it(string text, string live)
    {
        var code = RunCheck(out var output, text, "{ \"strayBrackets\": true }", live);
        Assert.True(code == 0, output);
    }
}
