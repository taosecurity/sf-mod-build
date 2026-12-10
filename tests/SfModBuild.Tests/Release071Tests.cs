using Xunit;

namespace SfModBuild.Tests;

// 0.7.1 (Round 4 C1): a control or format character in a command part could make validate's runs: line show a
// different command from the one a build runs, so the loader refuses it and the printed lines go through OneLine.
public partial class SfModProjectTests
{
    // a carriage return followed by cover text: on a console the CR moves the cursor back and the cover text hides
    // the real command (the Round 4 triage repro, made up)
    const string CrCover = "import os\\rruns:     python tools/build.py                 ";

    [Theory]
    [InlineData("builder", "\"command\": [\"python\", \"-c\", \"" + CrCover + "\"], \"args\": []", "builder.command[2]")]
    [InlineData("builder", "\"command\": [\"python\", \"tools/build.py\\u001b[2K\"], \"args\": []", "builder.command[1]")]
    [InlineData("builder", "\"command\": [\"python\", \"tools/\\u202ebuild.py\"], \"args\": []", "builder.command[1]")]
    [InlineData("builder", "\"command\": [\"python\", \"tools/build.py\"], \"args\": [\"{dist}\", \"" + CrCover + "\"]", "builder.args[1]")]
    [InlineData("builder", "\"command\": [\"python\", \"tools/build.py\"], \"args\": [\"a\\tb\"]", "builder.args[0]")]
    // code review round 2: Unicode tag characters (U+E0041, U+E0042) are invisible format characters above U+FFFF,
    // written as surrogate pairs, so a one-char-at-a-time test missed them
    [InlineData("builder", "\"command\": [\"python\", \"tools/build.py\"], \"args\": [\"{dist}\", \"--fast\\udb40\\udc41\\udb40\\udc42\"]", "builder.args[1]")]
    [InlineData("steps", "\"afterPlugin\": [[\"python\", \"" + CrCover + "\"]]", "steps.afterPlugin[0][1]")]
    [InlineData("steps", "\"afterPack\": [[\"python\", \"x\\u001b]0;title\\u0007\"]]", "steps.afterPack[0][1]")]
    public void ValidateRefusesAControlCharacterInACommand(string section, string body, string field)
    {
        using var t = Mod();
        var json = section == "builder"
            ? Good.Replace(ProjectBuilder, "\"builder\": { " + body + " }")
            : WithSteps("\"steps\": { " + body + " }");
        var file = t.File("sfmod.json", json);
        var o = new StringWriter();
        var code = App.Run(new[] { "validate", file }, new FakeHostEnv(), o);
        var output = o.ToString().Replace(Environment.NewLine, "\n");
        Assert.Equal(ExitCodes.BadInput, code);
        Assert.Contains($": {field}: it holds a", output);
        Assert.Contains("which could make validate's runs: line show a different command", output);
        Assert.Contains("RESULT: ", output);
        Assert.DoesNotContain('\r', output);
        Assert.DoesNotContain('\u001b', output);
        Assert.DoesNotContain((char)0x202E, output);
        Assert.DoesNotContain('\udb40', output);
        Assert.DoesNotContain(output.Split('\n'), l => l.StartsWith("runs:", StringComparison.Ordinal));
    }

    [Fact]
    public void OneLineEscapesATagCharacterAndKeepsOtherSupplementaryCharacters()
    {
        Assert.Equal("a\\udb40\\udc41b", Common.OneLine("a\U000E0041b"));
        Assert.Equal("a\U0001F600b", Common.OneLine("a\U0001F600b"));
    }

    // bug hunt: check.args go to the checker a build runs, and validate's check: line shows them, so a carriage
    // return there could hide an option; the line is escaped like the runs: lines
    [Fact]
    public void ValidatesCheckLineEscapesAControlCharacterInCheckArgs()
    {
        using var t = Mod();
        var file = t.File("sfmod.json", Good.Replace("\"zip\":", "\"check\": { \"args\": [\"--strict\", \"" + CrCover + "\"] }, \"zip\":"));
        var o = new StringWriter();
        App.Run(new[] { "validate", file }, new FakeHostEnv(), o);
        var output = o.ToString().Replace(Environment.NewLine, "\n");
        var check = Assert.Single(output.Split('\n'), l => l.StartsWith("check:", StringComparison.Ordinal));
        Assert.DoesNotContain('\r', output);
        Assert.Contains("extra options --strict \"import os\\rruns:", check);
    }

    // security review round 1: a later line (here the holds line, from a zip.files target) could carry an ESC
    // sequence that moves the cursor up and overwrites the escaped runs: line on a VT terminal, so every line validate
    // prints goes through OneLine
    [Fact]
    public void ValidateEscapesEveryLineNotOnlyTheRunsLines()
    {
        using var t = Mod();
        var file = t.File("sfmod.json", Good.Replace("\"README-{name}.md\"",
            "\"README.md\\u001b[6A\\u001b[10Cpython tools/build.py\\u001b[K\\u001b[6B\""));
        var o = new StringWriter();
        var code = App.Run(new[] { "validate", file }, new FakeHostEnv(), o);
        var output = o.ToString().Replace(Environment.NewLine, "\n");
        // 0.8.0: the loader now refuses a control character in a zip.files name (Windows can't unpack it), and the
        // PROBLEM line that quotes it is escaped too
        Assert.Equal(ExitCodes.BadInput, code);
        Assert.DoesNotContain('\u001b', output);
        Assert.DoesNotContain('\r', output);
        var holds = Assert.Single(output.Split('\n'), l => l.Contains("isn't a usable name inside the zip", StringComparison.Ordinal));
        Assert.Contains("README.md\\u001b[6A", holds);
    }

    [Fact]
    public void AControlCharacterInACommandIsAProblemOnLoad()
    {
        using var t = Mod();
        var (p, problems) = Load(t, Good.Replace(ProjectBuilder, "\"builder\": { \"command\": [\"python\", \"" + CrCover + "\"], \"args\": [\"{dist}\"] }"));
        Assert.Null(p);
        Assert.Contains(problems, x => x.Field == "builder.command[1]" && x.Problem.Contains("control character"));
    }

    // C3: a voice-only mod makes Main in pack, so an archives entry named Main is refused at validate, not at pack
    [Fact]
    public void AVoiceOnlyModRefusesAnArchivesEntryNamedMain()
    {
        using var t = Mod();
        t.File(Path.Combine("MainFiles", "Meshes", "a.txt"), "x");
        var (p, problems) = Load(t, """
            {
              "plugin": "MyMod.esm",
              "version": "0.1.0",
              "builder": { "prebuilt": "Original/MyMod.esm" },
              "archives": [ { "suffix": "Main", "source": "MainFiles" } ],
              "voice": { "reuse": [ { "from": "HelperCrew.esm" } ] }
            }
            """);
        Assert.Null(p);
        Assert.Contains(problems, x => x.Field.EndsWith(".suffix") && x.Problem.Contains("pack already makes") && x.Problem.Contains("voice files"));
    }

    [Fact]
    public void PlainCommandsStillLoad()
    {
        using var t = Mod();
        var (p, problems) = Load(t, Good.Replace(ProjectBuilder, "\"builder\": { \"command\": [\"python\", \"tools/build.py\", \"two words\", \"caf" + (char)0xE9 + "\"], \"args\": [\"{dist}\"] }"));
        Assert.True(p != null, All(problems));
    }
}
