using Xunit;

namespace SfModBuild.Tests;

// 0.8.0 ride-alongs (next steps 2 and 3): the leftovers of the 0.7.1 and 0.7.2 reviews that touch what the user reads.
public partial class SfModProjectTests
{
    [Theory]
    [InlineData("a͏b", "a\\u034fb")]        // combining grapheme joiner: default-ignorable, a mark
    [InlineData("a️b", "a\\ufe0fb")]        // variation selector
    [InlineData("aㅤb", "a\\u3164b")]        // Hangul filler: a letter a terminal draws as nothing
    [InlineData("aᅟb", "a\\u115fb")]        // Hangul choseong filler
    [InlineData("a͸b", "a\\u0378b")]        // unassigned
    [InlineData("a󠄀b", "a\\udb40\\udd00b")] // U+E0100, a variation selector above U+FFFF
    public void OneLineEscapesDefaultIgnorableAndUnassignedCodePoints(string text, string shown) =>
        Assert.Equal(shown, Common.OneLine(text));

    [Fact]
    public void OneLineEscapesALoneSurrogateHalf() =>
        Assert.Equal("a\\ud800b", Common.OneLine("a" + (char)0xD800 + "b"));

    [Fact]
    public void OneLineKeepsVisibleTextAsItIs()
    {
        const string text = "Café 中文 \U0001F600 tab\there";
        Assert.Equal(text, Common.OneLine(text));
    }

    [Fact]
    public void AnInvisibleFillerInACommandIsAProblemThatNamesIt()
    {
        using var t = Mod();
        var file = t.File("sfmod.json", Good.Replace(ProjectBuilder, "\"builder\": { \"command\": [\"python\", \"tools/build.py\"], \"args\": [\"{dist}\", \"--fast\\u034f\"] }"));
        var o = new StringWriter();
        var code = App.Run(new[] { "validate", file }, new FakeHostEnv(), o);
        var output = o.ToString();
        Assert.Equal(ExitCodes.BadInput, code);
        Assert.Contains("builder.args[1]: it holds an invisible character (U+034F", output);
        Assert.DoesNotContain('͏', output);
    }

    // a soft hyphen is an invisible format character, not a control character
    [Fact]
    public void ASoftHyphenIsntCalledAControlCharacter()
    {
        using var t = Mod();
        var (_, problems) = Load(t, Good.Replace(ProjectBuilder, "\"builder\": { \"command\": [\"python\", \"tools/bu\\u00adild.py\"], \"args\": [\"{dist}\"] }"));
        var text = All(problems);
        Assert.Contains("builder.command[1]: it holds an invisible character (U+00AD", text);
        Assert.DoesNotContain("control character", text);
    }

    [Fact]
    public void OneLineWriterWritesRealLineBreaksAndEscapesEveryOverload()
    {
        var inner = new StringWriter { NewLine = "\n" };
        var w = new Validate.OneLineWriter(inner) { NewLine = "\n" };
        w.WriteLine("first\u001b[2A");
        w.WriteLine();
        w.WriteLine(42);
        w.Write("a\rb".ToCharArray());
        w.WriteLine(new object[] { "x‮y" }[0]);
        Assert.Equal("first\\u001b[2A\n\n42\na\\rbx\\u202ey\n", inner.ToString());
    }

    // validate's args and check lines quote each argument as the build does, so one argument with a space doesn't
    // read as two, and a .cmd step's runs: line shows the cmd.exe quoting the run uses ("a,b", not a,b)
    [Fact]
    public void ValidateQuotesArgumentsAsTheBuildDoes()
    {
        using var t = Mod();
        var fix = t.File(Path.Combine("tools", "fix.cmd"), "@echo off");
        var json = Good.Replace(ProjectBuilder, "\"builder\": { \"command\": [\"python\", \"tools/build.py\"], \"args\": [\"{dist}\", \"My Folder\"] }, "
                + "\"steps\": { \"afterPlugin\": [[\"tools/fix.cmd\", \"a,b\"]] }")
            .Replace("\"zip\":", "\"check\": { \"args\": [\"--note\", \"two words\"] }, \"zip\":");
        var file = t.File("sfmod.json", json);
        var o = new StringWriter();
        var code = App.Run(new[] { "validate", file }, new FakeHostEnv(), o);
        var lines = o.ToString().Replace(Environment.NewLine, "\n").Split('\n');
        Assert.True(code == ExitCodes.Ok, string.Join("\n", lines));
        Assert.Contains(lines, l => l == "          args {dist} \"My Folder\"");
        Assert.Contains(lines, l => l.StartsWith("runs:     python tools/build.py {dist} \"My Folder\"", StringComparison.Ordinal));
        Assert.Contains(lines, l => l == $"runs:     (steps.afterPlugin[0]) {Common.Quote(fix)} \"a,b\"");
        Assert.Contains(lines, l => l.StartsWith("check:", StringComparison.Ordinal) && l.EndsWith("extra options --note \"two words\"", StringComparison.Ordinal));
    }
}

public partial class SfModProjectTests
{
    // 0.7.1 review leftover: a zip.files name with a character Windows refuses passed validate and made a zip that
    // players on Windows couldn't unpack
    [Theory]
    [InlineData("README?.md")]
    [InlineData("Docs/Read|me.md")]
    [InlineData("README-{name}.md ")]
    [InlineData("Docs /README.md")]
    public void AZipFilesNameWindowsCantUnpackIsAProblem(string target)
    {
        using var t = Mod();
        var (p, problems) = Load(t, Good.Replace("\"README-{name}.md\"", "\"" + target + "\""));
        Assert.Null(p);
        Assert.Contains(problems, x => x.Field == "zip.files[\"README.md\"]" && x.Problem.Contains("isn't a usable name inside the zip"));
    }
}

public partial class VoiceTests
{
    // 0.7.1 review leftover: before the voice step had run, validate's plugin, xbox and holds lines left out Main,
    // though a build makes the voice files and pack puts them in Main
    [Fact]
    public void ValidateShowsMainForAVoiceModBeforeTheVoiceStepRuns()
    {
        using var r = new Rig(Json.Replace("\"voice\":", "\"xbox\": true, \"voice\":"));
        var sw = new StringWriter();
        Assert.Equal(0, App.Run(new[] { "validate", r.Sfmod }, r.Env, sw));
        var lines = sw.ToString().Replace(Environment.NewLine, "\n").Split('\n');
        Assert.Contains(lines, l => l.StartsWith("plugin:   MyMod.esm (archive \"MyMod - Main.ba2\")", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("xbox:     yes, \"MyMod - Main_xbox.ba2\", \"MyMod - Main_ps.ba2\"", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.TrimStart().StartsWith("holds MyMod.esm, MyMod - Main.ba2", StringComparison.Ordinal));
    }
}

// 0.7.2 review leftover: every refusal of an output folder said "set <field> to a folder of its own", which is the
// wrong fix when the mod's folder is inside the game's, a link is on the way or the voice.out data folder is a link
public partial class VoiceTests
{
    [Fact]
    public void VoiceOutFixesNameTheCause()
    {
        using var r = new Rig();
        var p = SfModProject.Load(r.Sfmod, new List<ProjectProblem>())!;
        Assert.Contains("game's folder", Voice.UnsafeOut(p, p.Voice!, new[] { p.Folder }, out var fix));
        Assert.StartsWith("keep the mod's folder outside the game's folder", fix);
        var outside = r.T.Dir("outside");
        Directory.CreateDirectory(Path.GetDirectoryName(p.Voice!.Data)!);
        Link(p.Voice.Data, outside);
        Assert.StartsWith("the voice.out data folder " + p.Voice.Data + " is a link or junction", Voice.UnsafeOut(p, p.Voice, new[] { r.Game }, out fix));
        Assert.StartsWith("remove the link or junction " + p.Voice.Data + " ", fix);
    }
}

public partial class CompileTests
{
    [Fact]
    public void AModInsideTheGameFolderGetsTheMoveTheModFix()
    {
        var (t, sfmod, game, env) = Setup();
        using (t)
        {
            // the made-up game's folder holds the whole mod, so every output folder of the mod is inside it
            var outer = Fake.Game(t, ".");
            File.Copy(Path.Combine(game, "Tools", "ContentResources.zip"), Path.Combine(outer, "Tools", "ContentResources.zip"), overwrite: true);
            var code = RunApp(env, out var output, "compile", sfmod, "--game", outer);
            Assert.Equal(ExitCodes.BadInput, code);
            Assert.Contains("RESULT: CANNOT COMPILE (the stage folder", output);
            Assert.Contains("Fix: keep the mod's folder outside the game's folder", output);
        }
    }

    [Fact]
    public void AStageThroughALinkGetsTheRemoveTheLinkFix()
    {
        var (t, sfmod, game, env) = Setup(Json.Replace("\"version\": \"0.1.0\",", "\"version\": \"0.1.0\", \"stage\": \"lnk/stage\","));
        using (t)
        {
            var outside = t.Dir("outside");
            var lnk = Path.Combine(Path.GetDirectoryName(sfmod)!, "lnk");
            VoiceTests.MakeLink(lnk, outside);
            var code = RunApp(env, out var output, "compile", sfmod, "--game", game);
            Assert.Equal(ExitCodes.BadInput, code);
            Assert.Contains("RESULT: CANNOT COMPILE (the stage folder", output);
            Assert.Contains("Fix: remove the link or junction it names (removing a link leaves what it points to alone)", output);
        }
    }
}

public partial class ZipCheckBuildTests
{
    // check.args isn't refused by the loader, so a line break in it could add a fake line to the build log, and a
    // check.checker file name could hold a text-direction mark that reorders the "checking" line. The file on disk
    // ends in .dat, never a program extension: a text-direction mark plus .exe is a disguised program to Defender
    [Fact]
    public void TheCheckerLinesInTheOutputAndTheLogAreEscaped()
    {
        var json = Json.Replace("\"xbox\": false,", "\"xbox\": false, \"check\": { \"checker\": \"tools/chk\\u202egpj.dat\", \"args\": [\"x\\nRESULT: OK made-up\"] },");
        var (t, sfmod, game, env) = Setup(json);
        using (t)
        {
            t.File(Path.Combine("mod", "tools", "chk‮gpj.dat"), "made-up checker");
            Assert.Equal(ExitCodes.Ok, RunApp(env, out _, "zip", sfmod));
            env.ExecResult = FakeChecker;
            var log = Path.Combine(t.Path, "check-log.txt");
            var code = RunApp(env, out var output, "check", sfmod, "--game", game, "--log", log);
            Assert.True(code == ExitCodes.Ok, output);
            Assert.DoesNotContain('‮', output);
            Assert.Contains("with chk\\u202egpj.dat", output);
            var text = File.ReadAllText(log);
            Assert.DoesNotContain('‮', text);
            Assert.Contains("x\\nRESULT: OK made-up", text);
            Assert.DoesNotContain(text.Split('\n'), l => l.Contains("RESULT: OK made-up") && !l.Contains("x\\nRESULT"));
        }
    }
}

public partial class VoiceTests
{
    // 0.7.2 review leftover: pack copies the voice step's files into the archives, so a link inside voice.out\data
    // would put a file from outside the mod into Main; pack now runs the voice step's own voice.out checks
    [Fact]
    public void PackRefusesALinkInsideVoiceOutData()
    {
        using var r = new Rig();
        Assert.Equal(0, r.Run(out var voiceOut));
        r.T.File(Path.Combine("game", "Tools", "Archive2", "Archive2.exe"), "made-up archive2");
        var outside = r.T.Dir("outside");
        var p = SfModProject.Load(r.Sfmod, new List<ProjectProblem>())!;
        var link = Path.Combine(p.Voice!.Data, "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "Linked");
        Link(link, outside);
        var sw = new StringWriter();
        var code = App.Run(new[] { "pack", r.Sfmod, "--game", r.Game }, r.Env, sw);
        var output = sw.ToString();
        Assert.Equal(ExitCodes.BadInput, code);
        Assert.Contains("RESULT: CANNOT PACK (", output);
        Assert.Contains("link or junction", output);
        Assert.Contains("Fix: remove the link or junction " + link, output);
    }

    // 0.7.2 review leftover: cache.json and wwise\copied-from.txt are written in place, so a file link there would
    // make the voice step write over the file it points to (0.12.1: the mark of an unfinished run too)
    [Theory]
    [InlineData("cache.json")]
    [InlineData("voice-unfinished.txt")]
    public void AFileLinkOnAFileVoiceWritesIsRefused(string name)
    {
        using var r = new Rig();
        var p = SfModProject.Load(r.Sfmod, new List<ProjectProblem>())!;
        var outside = r.T.File(Path.Combine("outside", "keep.txt"), "the user's own file");
        Directory.CreateDirectory(p.Voice!.Out);
        var cache = Path.Combine(p.Voice.Out, name);
        try { File.CreateSymbolicLink(cache, outside); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; } // no file symlinks without admin or Developer Mode
        Assert.Contains("is a link to", Voice.UnsafeOut(p, p.Voice, new[] { r.Game }, out var fix));
        Assert.StartsWith("remove the link " + cache, fix);
        Assert.NotEqual(0, r.Run(out var o));
        Assert.Contains("RESULT: CANNOT MAKE VOICE (", o);
        Assert.Equal("the user's own file", File.ReadAllText(outside));
    }

    // 0.7.2 review leftover: the user's own Wwise project inside voice.out\work was emptied with work
    [Fact]
    public void AWwiseProjectInsideVoiceOutWorkIsKept()
    {
        using var r = new Rig(Json.Replace("\"source\": \"Voice\"", "\"source\": \"Voice\", \"wwiseProject\": \".build/voice/work/MyWwise\""));
        var wproj = r.T.File(Path.Combine("mod", ".build", "voice", "work", "MyWwise", "MyWwise.wproj"), "made-up wwise project");
        var p = SfModProject.Load(r.Sfmod, new List<ProjectProblem>())!;
        Assert.Contains("which the build could delete there", Voice.UnsafeOut(p, p.Voice!, new[] { r.Game }));
        Assert.NotEqual(0, r.Run(out _));
        Assert.True(File.Exists(wproj));
    }
}
