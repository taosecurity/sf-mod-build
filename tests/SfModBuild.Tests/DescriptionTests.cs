using Xunit;

namespace SfModBuild.Tests;

/// <summary>0.8.0: sf-mod-build description turns the mod's FEATURES Markdown into plain text for the Creation Kit's
/// Description box: whole sections and stated sentences left out, the 10,000-character limit checked, CRLF line ends.
/// Every mod and text here is made up.</summary>
public class DescriptionTests
{
    const string Features = """
        # Made-Up Toaster

        Version: 0.1.0
        Category: Gameplay

        ## Short description

        A made-up mod that adds a talking toaster.

        ## Full description

        The **toaster** talks. See [the guide](https://example.com/guide) for more,
        or visit https://example.com/toaster. It also *hums*. See the zip for the source.

        ### What it adds

        - A toaster with `MUT_Toaster` as its ID.
        - Bread:
          - white
          - rye

        ```
        coc MadeUpKitchen
        ```

        ### Building from source

        Run the builder.

        ## Requirements

        None.
        """;

    static string Project(string creations = "") => """
        {
          "plugin": "MadeUpToaster.esm",
          "version": "0.1.0",
          "builder": { "command": ["python", "tools/build.py"], "args": ["{dist}"] },
        """ + creations + """
        }
        """;

    static TempDir Mod(string creations = "", string? features = Features)
    {
        var t = new TempDir();
        t.File("sfmod.json", Project(creations));
        if (features != null) t.File("FEATURES.md", features);
        return t;
    }

    static int RunApp(out string output, params string[] args)
    {
        var sw = new StringWriter();
        var code = App.Run(args, new FakeHostEnv(), sw);
        output = sw.ToString();
        return code;
    }

    /// <summary>Runs description with --out and returns the exit code, stdout and the written text (null if none).</summary>
    static (int Code, string Output, string? Text) Describe(TempDir t, params string[] more)
    {
        var outFile = Path.Combine(t.Path, "out", "description.txt");
        var args = new List<string> { "description", Path.Combine(t.Path, "sfmod.json"), "--out", outFile };
        args.AddRange(more);
        var code = RunApp(out var output, args.ToArray());
        return (code, output, File.Exists(outFile) ? File.ReadAllText(outFile) : null);
    }

    [Fact]
    public void MarkdownBecomesPlainText()
    {
        using var t = Mod();
        var (code, output, text) = Describe(t);
        Assert.True(code == ExitCodes.Ok, output);
        var lf = text!.Replace("\r\n", "\n");
        Assert.StartsWith("The toaster talks. See the guide (https://example.com/guide) for more, or visit https://example.com/toaster\n\nIt also hums.", lf);
        Assert.Contains("\n\nWHAT IT ADDS\n\n- A toaster with MUT_Toaster as its ID.\n- Bread:\n   - white\n   - rye\n\ncoc MadeUpKitchen\n\n", lf);
        Assert.Contains("\n\nREQUIREMENTS\n\nNone.", lf);
        Assert.DoesNotContain("**", lf);
        Assert.DoesNotContain("`", lf);
        Assert.DoesNotContain("#", lf);
        Assert.DoesNotContain("](", lf);
        // the page fields are listed, not put into the description
        Assert.DoesNotContain("FULL DESCRIPTION", lf);
        Assert.DoesNotContain("Version:", lf);
        Assert.DoesNotContain("Category:", lf);
        Assert.DoesNotContain("talking toaster", lf);
        Assert.Contains("title: Made-Up Toaster", output);
        Assert.Contains("short description (42 characters): A made-up mod that adds a talking toaster.", output);
        Assert.Contains("RESULT: OK", output);
    }

    [Fact]
    public void ADroppedSectionAndADroppedSentenceAreGone()
    {
        using var t = Mod("""
              "creations": { "drop": ["Building from source"], "dropSentences": ["See the zip for the source."] },
            """);
        var (code, output, text) = Describe(t);
        Assert.True(code == ExitCodes.Ok, output);
        Assert.DoesNotContain("BUILDING FROM SOURCE", text);
        Assert.DoesNotContain("Run the builder.", text);
        Assert.DoesNotContain("See the zip", text);
        Assert.Contains("It also hums.\r\n\r\nWHAT IT ADDS", text);
        Assert.Contains("coc MadeUpKitchen\r\n\r\nREQUIREMENTS", text);
        Assert.Contains("left out: Building from source", output);
        Assert.Contains("sentence left out: See the zip for the source.", output);
    }

    [Fact]
    public void ADropThatMatchesNothingIsBadInput()
    {
        using var t = Mod("""
              "creations": { "drop": ["Installation"], "dropSentences": ["Nobody wrote this sentence."] },
            """);
        var (code, output, text) = Describe(t);
        Assert.Equal(ExitCodes.BadInput, code);
        Assert.Contains("Installation", output);
        Assert.Contains("Nobody wrote this sentence.", output);
        Assert.Null(text);
    }

    [Fact]
    public void WritesCrlfLineEndsWithoutABom()
    {
        using var t = Mod();
        var (code, output, _) = Describe(t);
        Assert.True(code == ExitCodes.Ok, output);
        var bytes = File.ReadAllBytes(Path.Combine(t.Path, "out", "description.txt"));
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "no BOM");
        for (var i = 0; i < bytes.Length; i++)
            if (bytes[i] == (byte)'\n') Assert.True(i > 0 && bytes[i - 1] == (byte)'\r', $"bare LF at byte {i}");
        Assert.True(bytes.Length > 2 && bytes[^2] == '\r' && bytes[^1] == '\n', "ends with CRLF");
    }

    [Fact]
    public void WithoutOutTheTextGoesToStdoutWithCrlf()
    {
        using var t = Mod();
        var code = RunApp(out var output, "description", Path.Combine(t.Path, "sfmod.json"));
        Assert.Equal(ExitCodes.Ok, code);
        Assert.StartsWith("The toaster talks.", output);
        Assert.Contains("WHAT IT ADDS\r\n", output);
        Assert.DoesNotContain("RESULT:", output);
    }

    [Theory]
    [InlineData(10_000, ExitCodes.Ok)]
    [InlineData(10_001, ExitCodes.Failed)]
    public void TheTenThousandCharacterLimitIsChecked(int length, int expected)
    {
        using var t = Mod(features: "# Long\n\n## Full description\n\n" + new string('a', length) + "\n");
        var (code, output, text) = Describe(t);
        Assert.Equal(expected, code);
        if (expected == ExitCodes.Ok)
        {
            Assert.Equal(length + 2, text!.Length); // the text and its closing CRLF
            Assert.Contains("10,000 characters of 10,000", output);
        }
        else
        {
            Assert.Null(text);
            Assert.Contains("RESULT: TOO LONG (10,001 characters", output);
            Assert.Contains("10,000", output);
        }
    }

    [Fact]
    public void LineBreaksCountAsTwoCharacters()
    {
        // 4,999 + CRLF + 4,999 = 10,000 as the box counts it; with a line break counted as one it would look like 9,999
        using var t = Mod(features: "# Long\n\n## Full description\n\n```\n" + new string('a', 4_999) + "\n" + new string('b', 4_999) + "\n```\n");
        var (code, output, _) = Describe(t);
        Assert.True(code == ExitCodes.Ok, output);
        Assert.Contains("10,000 characters of 10,000", output);
    }

    [Fact]
    public void AMissingFeaturesFileIsBadInput()
    {
        using var t = Mod(features: null);
        var (code, output, text) = Describe(t);
        Assert.Equal(ExitCodes.BadInput, code);
        Assert.Contains("RESULT: CANNOT DESCRIBE", output);
        Assert.Contains("FEATURES.md", output);
        Assert.Null(text);
        var (code2, output2, _) = Describe(t, "--features", Path.Combine(t.Path, "Nope.md"));
        Assert.Equal(ExitCodes.BadInput, code2);
        Assert.Contains("Nope.md", output2);
    }

    [Fact]
    public void FeaturesComesFromTheProjectThenTheOption()
    {
        using var t = Mod("""
              "creations": { "features": "docs/FEATURES-MadeUpToaster.md" },
            """, features: null);
        t.File(Path.Combine("docs", "FEATURES-MadeUpToaster.md"), "# Docs\n\n## Full description\n\nFrom the project.\n");
        t.File("Other.md", "# Other\n\n## Full description\n\nFrom the option.\n");
        var (code, output, text) = Describe(t);
        Assert.True(code == ExitCodes.Ok, output);
        Assert.Equal("From the project.\r\n", text);
        var (code2, output2, text2) = Describe(t, "--features", Path.Combine(t.Path, "Other.md"));
        Assert.True(code2 == ExitCodes.Ok, output2);
        Assert.Equal("From the option.\r\n", text2);
    }

    [Fact]
    public void ABadCreationsSectionIsAProjectProblem()
    {
        using var t = Mod("""
              "creations": { "drop": [3], "dropSentence": [] },
            """);
        var code = RunApp(out var output, "validate", Path.Combine(t.Path, "sfmod.json"));
        Assert.Equal(ExitCodes.BadInput, code);
        Assert.Contains("creations.drop[0]", output);
        Assert.Contains("creations.dropSentence", output);
        Assert.Contains("did you mean \"dropSentences\"", output);
    }

    // code review round 2: a link written "text at address" (text ending in ")" or inside parentheses) kept the period
    // or comma right after the address, so clicking it opened a broken address
    [Theory]
    [InlineData("Try [Made-Up Toaster (beta)](https://example.com/toaster). It hums.", "Try Made-Up Toaster (beta) at https://example.com/toaster\n\nIt hums.")]
    [InlineData("Try [Made-Up Toaster (beta)](https://example.com/toaster), then hum.", "Try Made-Up Toaster (beta) at https://example.com/toaster then hum.")]
    [InlineData("It hums (see [the guide](https://example.com/guide).)", "It hums (see the guide at https://example.com/guide)")]
    [InlineData("See [the guide](https://example.com/guide). It hums.", "See the guide (https://example.com/guide). It hums.")]
    public void AnAddressNeverHasAPeriodOrCommaRightAfterIt(string markdown, string expected) =>
        Assert.Equal(expected, Description.Inline(markdown, "\n\n"));

    // code review round 3: a dropSentences entry that is only part of a sentence cut the sentence in two and was
    // reported as a sentence left out ("Read the README. for more.", exit 0)
    [Theory]
    [InlineData("See the zip")]                      // the start of a sentence only
    [InlineData("See the zip for the source")]       // the sentence without its period
    [InlineData("the zip for the source.")]          // the end of a sentence only
    public void APartOfASentenceIsNotLeftOut(string part)
    {
        using var t = Mod($$"""
              "creations": { "dropSentences": ["{{part}}"] },
            """);
        var (code, output, text) = Describe(t);
        Assert.Equal(ExitCodes.BadInput, code);
        Assert.Contains("isn't a whole sentence", output);
        Assert.DoesNotContain("sentence left out", output);
        Assert.Null(text);
    }

    // code review round 3: without --out the text went to stdout in the console's code page (437 on most Windows
    // PCs), so a dash, curly quotes or an accented letter came out as "-", '"' or another byte
    [Fact]
    public async Task WithoutOutTheTextIsUtf8OnStdout()
    {
        using var t = Mod(features: """
            # Made-Up Toaster

            ## Full description

            A made-up toaster — it says “hello” at the café.
            """);
        var dll = typeof(App).Assembly.Location;
        var dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet";
        var start = new System.Diagnostics.ProcessStartInfo(dotnet)
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var a in new[] { "exec", dll, "description", Path.Combine(t.Path, "sfmod.json") }) start.ArgumentList.Add(a);
        using var run = System.Diagnostics.Process.Start(start)!;
        var bytes = new MemoryStream();
        var copy = run.StandardOutput.BaseStream.CopyToAsync(bytes);
        var errors = run.StandardError.ReadToEndAsync();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await run.WaitForExitAsync(limit.Token);
        await copy;
        Assert.True(run.ExitCode == ExitCodes.Ok, await errors);
        var said = new System.Text.UTF8Encoding(false, true).GetString(bytes.ToArray());
        Assert.Equal("A made-up toaster — it says “hello” at the café.\r\n", said);
    }

    // code review round 4: a whole list item couldn't be left out (refused as "no space or paragraph break before or
    // after it"), and leaving out the first item of a list joined the rest of the list to the paragraph above it
    [Theory]
    [InlineData("Intro.\n\n- One.\n- Two.\n- Three.", "- Two.", "Intro.\n\n- One.\n- Three.")]
    [InlineData("Intro.\n\n- One.\n- Two.\n- Three.", "- One.", "Intro.\n\n- Two.\n- Three.")]
    [InlineData("Intro.\n\n- One.\n- Three.\n\nOutro.", "- Three.", "Intro.\n\n- One.\n\nOutro.")]
    [InlineData("Intro.\n\n- Only.\n\nOutro.", "- Only.", "Intro.\n\nOutro.")]
    [InlineData("- Bread:\n  - white\n  - rye\n\nOutro.", "- white", "- Bread:\n   - rye\n\nOutro.")]
    [InlineData("1. One.\n2. Two.", "2. Two.", "1. One.")]
    [InlineData("Intro.\n\nOutro.", "Outro.", "Intro.")]
    [InlineData("Intro.\n\nOutro.", "Intro.", "Outro.")]
    [InlineData("One. Two. Three.", "Two.", "One. Three.")]
    [InlineData("One. Two. Three.", "One.", "Two. Three.")]
    [InlineData("One. Two. Three.", "Three.", "One. Two.")]
    public void AWholeLineOrSentenceIsLeftOutAndTheBlocksStay(string markdown, string sentence, string expected)
    {
        var r = Description.Make(markdown, Array.Empty<string>(), new[] { sentence });
        Assert.Empty(r.Problems);
        Assert.Equal(expected, r.Text);
        Assert.Equal(new[] { sentence }, r.DroppedSentences);
    }

    [Fact]
    public void AListItemWithoutItsMarkerIsRefusedWithAFixThatNamesTheMarker()
    {
        var r = Description.Make("Intro.\n\n- One.\n- Two.", Array.Empty<string>(), new[] { "Two." });
        var p = Assert.Single(r.Problems);
        Assert.Contains("isn't a whole sentence", p);
        Assert.Contains("a whole list item", p);
    }

    // 0.9.0 (next step 3, the 0.8.x nits): 4-space code was read as a paragraph, a lazy list line (a list item's text
    // going on at the left edge) became a paragraph of its own, and a blank line between list items split the list
    [Theory]
    [InlineData("Intro.\n\n    coc MadeUpKitchen\n    player.additem f 1\n\nOutro.", "Intro.\n\ncoc MadeUpKitchen\nplayer.additem f 1\n\nOutro.")]
    [InlineData("Intro.\n\n\tcoc MadeUpKitchen\n\n\tqqq\n\nOutro.", "Intro.\n\ncoc MadeUpKitchen\n\nqqq\n\nOutro.")]
    [InlineData("Intro.\n\n      if (x)\n          go();\n\nOutro.", "Intro.\n\n  if (x)\n      go();\n\nOutro.")]
    [InlineData("Intro text that\n    goes on.", "Intro text that goes on.")]
    [InlineData("- One item that\ngoes on.\n- Two.", "- One item that goes on.\n- Two.")]
    [InlineData("- Bread:\n  - white bread that\nis soft\n- Two.", "- Bread:\n   - white bread that is soft\n- Two.")]
    [InlineData("- One.\n\n- Two.\n\nOutro.", "- One.\n- Two.\n\nOutro.")]
    [InlineData("1. One.\n\n2. Two.", "1. One.\n2. Two.")]
    [InlineData("- Bread:\n\n  - white\n\n  - rye\n\nOutro.", "- Bread:\n   - white\n   - rye\n\nOutro.")]
    [InlineData("- One.\n\n  More about one.\n- Two.", "- One. More about one.\n- Two.")]
    [InlineData("- One.\n- Two.\n\nOutro.", "- One.\n- Two.\n\nOutro.")]
    [InlineData("- One.\n\n| a | b |\n|---|---|\n| 1 | 2 |", "- One.\n\n| a | b |\n| 1 | 2 |")]
    public void IndentedCodeLazyListLinesAndLooseListsReadAsTheyShow(string markdown, string expected)
    {
        var r = Description.Make(markdown, Array.Empty<string>(), Array.Empty<string>());
        Assert.Empty(r.Problems);
        Assert.Equal(expected, r.Text);
    }

    // 0.9.0 (next step 3): naming a heading and a subheading under it in creations.drop reported the subheading as
    // matching nothing (exit 2), though it was left out with its parent
    [Fact]
    public void ASubheadingUnderADroppedHeadingCountsAsMatched()
    {
        var r = Description.Make("## Keep\n\nk\n\n## Building\n\nb\n\n### From source\n\ns\n\n## After\n\na",
            new[] { "Building", "from source" }, Array.Empty<string>());
        Assert.Empty(r.Problems);
        Assert.Equal("KEEP\n\nk\n\nAFTER\n\na", r.Text);
        Assert.Equal(new[] { "Building", "from source" }, r.Dropped);
    }

    // 0.9.0 (next step 3): without --out the PROBLEM and RESULT lines went to stdout, so `description > file` on a
    // failure filled the file with them; now stdout carries only the description and the rest goes to stderr
    [Fact]
    public void WithoutOutAFailureWritesNothingToStdout()
    {
        using var t = Mod(creations: """
              "creations": { "drop": ["No Such Heading"] },
            """);
        var code = RunApp(out var output, "description", Path.Combine(t.Path, "sfmod.json"));
        Assert.Equal(ExitCodes.BadInput, code);
        Assert.Equal("", output);
        using var t2 = Mod(features: "# Long\n\n## Full description\n\n" + new string('a', 10_001) + "\n");
        code = RunApp(out output, "description", Path.Combine(t2.Path, "sfmod.json"));
        Assert.Equal(ExitCodes.Failed, code);
        Assert.Equal("", output);
        using var t3 = Mod(features: null);
        code = RunApp(out output, "description", Path.Combine(t3.Path, "sfmod.json"));
        Assert.Equal(ExitCodes.BadInput, code);
        Assert.Equal("", output);
    }

    [Fact]
    public async Task WithoutOutTheProblemAndResultLinesAreOnStderr()
    {
        using var t = Mod(creations: """
              "creations": { "drop": ["No Such Heading"] },
            """);
        var dll = typeof(App).Assembly.Location;
        var dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet";
        var start = new System.Diagnostics.ProcessStartInfo(dotnet)
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var a in new[] { "exec", dll, "description", Path.Combine(t.Path, "sfmod.json") }) start.ArgumentList.Add(a);
        using var run = System.Diagnostics.Process.Start(start)!;
        var said = run.StandardOutput.ReadToEndAsync();
        var errors = run.StandardError.ReadToEndAsync();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await run.WaitForExitAsync(limit.Token);
        Assert.Equal(ExitCodes.BadInput, run.ExitCode);
        Assert.Equal("", await said);
        var err = await errors;
        Assert.Contains("PROBLEM: creations.drop: no heading reads \"No Such Heading\"", err);
        Assert.Contains("RESULT: CANNOT DESCRIBE", err);
    }
}
