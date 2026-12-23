using System.Text.RegularExpressions;
using Xunit;

namespace SfModBuild.Tests;

public partial class VoiceTests
{
    const string Json = """
        {
          "plugin": "MyMod.esm",
          "version": "0.1.0",
          "builder": { "prebuilt": "Original/MyMod.esm" },
          "voice": { "source": "Voice" }
        }
        """;

    const string Header = "VOICE TYPE\tFILENAME\tRESPONSE TEXT\tFACE\tSCRIPT NOTES\tSEX\tFULL PATH\tINFO\tRESPONSE\r\n";

    static string Row(string vt, string file, string text, string sex = "female") =>
        $"{vt}\t{file}\t{text}\t\t\t{sex}\tData\\Sound\\Voice\\MyMod.esm\\{vt}\\{file}.wem\t000800:MyMod.esm\t1\r\n";

    /// <summary>A made-up .wem: a RIFF WAVE header whose fmt chunk has the format tag (0x3041 Opus as the consoles
    /// take, 0xFFFF Vorbis as on PC), then a data chunk holding the text.</summary>
    static byte[] Riff(ushort tag, string payload)
    {
        var data = System.Text.Encoding.UTF8.GetBytes(payload);
        var s = new MemoryStream();
        void Ascii(string x) => s.Write(System.Text.Encoding.ASCII.GetBytes(x));
        Ascii("RIFF");
        s.Write(BitConverter.GetBytes((uint)(4 + 8 + 16 + 8 + data.Length)));
        Ascii("WAVE");
        Ascii("fmt ");
        s.Write(BitConverter.GetBytes(16u));
        s.Write(BitConverter.GetBytes(tag));
        s.Write(new byte[14]);
        Ascii("data");
        s.Write(BitConverter.GetBytes((uint)data.Length));
        s.Write(data);
        return s.ToArray();
    }

    /// <summary>A plugin made of a TES4 header only (HEDR, the MAST fields, DATA after each), as a builder writes it.</summary>
    static byte[] Tes4(params string[] masters)
    {
        var body = new MemoryStream();
        void Sub(string type, byte[] data)
        {
            body.Write(System.Text.Encoding.ASCII.GetBytes(type));
            body.Write(BitConverter.GetBytes((ushort)data.Length));
            body.Write(data);
        }
        Sub("HEDR", new byte[12]);
        foreach (var m in masters)
        {
            Sub("MAST", System.Text.Encoding.UTF8.GetBytes(m + "\0"));
            Sub("DATA", new byte[8]);
        }
        var rec = new MemoryStream();
        rec.Write(System.Text.Encoding.ASCII.GetBytes("TES4"));
        rec.Write(BitConverter.GetBytes((uint)body.Length));
        rec.Write(new byte[16]);
        rec.Write(body.ToArray());
        return rec.ToArray();
    }

    /// <summary>A made-up mod with a built plugin in dist, a fake game with the Creation Kit's voice tools, a fake
    /// Wwise (WWISEROOT) and sf-mod-check on PATH. The fake programs write what the real ones would.</summary>
    sealed class Rig : IDisposable
    {
        public TempDir T { get; } = new();
        public string Sfmod { get; }
        public string Game { get; }
        public FakeHostEnv Env { get; }
        public string Tsv { get; set; } = Header + Row("npcfmyvoice", "0001A2B3", "Hello there.") + Row("npcfmyvoice", "0001A2B4", "\"She said \"\"run\"\".\"");
        public int CheckerExit { get; set; }
        public List<string> WwiseSources { get; } = new();
        public List<string> LipArgs { get; } = new();
        /// <summary>The platforms of each Wwise run, space-separated.</summary>
        public List<string> Platforms { get; } = new();
        /// <summary>The .wem files the fake vgmstream decoded.</summary>
        public List<string> Decoded { get; } = new();
        /// <summary>The fmt tag the fake Wwise writes for a console platform (0x3041 Opus, as the real one does).</summary>
        public ushort ConsoleTag { get; set; } = 0x3041;

        public Rig(string json = Json)
        {
            T.File(Path.Combine("mod", "Original", "MyMod.esm"), "made-up plugin");
            T.File(Path.Combine("mod", "dist", "MyMod.esm"), "made-up plugin");
            Sfmod = T.File(Path.Combine("mod", "sfmod.json"), json);
            Game = Fake.Game(T, "game");
            T.Dir(Path.Combine("game", "Data"));
            foreach (var f in new[] { Path.Combine("LipGenerator", "LipGenerator.exe"), Path.Combine("FaceFX", "ffxc.exe"), Path.Combine("FaceFX", "GenesisDefault.facefx"),
                         Path.Combine("FaceFX", "StarfieldHumanFemale.facefx"), Path.Combine("FaceFX", "StarfieldHumanMale.facefx"), Path.Combine("wwise", "Starfield", "Starfield.wproj"),
                         Path.Combine("wwise", "Starfield", "Conversion Settings", "Default Work Unit.wwu") })
                T.File(Path.Combine("game", "Tools", f), "made-up tool");
            T.File(Path.Combine("Wwise2021.1.14.8108", "Authoring", "x64", "Release", "bin", "WwiseConsole.exe"), "made-up wwise");
            Env = Fake.EnvWithPath(T, "sf-mod-check");
            Env.Vars["WWISEROOT"] = Path.Combine(T.Path, "Wwise2021.1.14.8108");
            Env.ExecResult = Exec;
            Wav("npcfmyvoice", "0001A2B3", "wav one");
            Wav("npcfmyvoice", "0001A2B4", "wav two");
        }

        public string Mod(params string[] parts) => Path.Combine(new[] { T.Path, "mod" }.Concat(parts).ToArray());
        public string Data(string vt, string file) => Mod(".build", "voice", "data", "Sound", "Voice", "MyMod.esm", vt, file);
        /// <summary>A console copy: folder is "data-xbox" or "data-ps".</summary>
        public string Console(string folder, string owner, string vt, string file) => Mod(".build", "voice", folder, "Sound", "Voice", owner, vt, file);
        public void Wav(string vt, string id, string content) => T.File(Path.Combine("mod", "Voice", vt, id + ".wav"), content);

        static List<string> Split(string args) =>
            Regex.Matches(args, "\"([^\"]*)\"|(\\S+)").Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).ToList();

        /// <summary>The voice-lines list of another plugin (a replaced master), by file name.</summary>
        public Dictionary<string, string> PluginTsv { get; } = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Made-up archives: full path to (name inside, lower case with /) to content.</summary>
        public Dictionary<string, Dictionary<string, string>> Archives { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<string> Listed { get; } = new();
        /// <summary>What each Archive2 run packed, by archive file name: its command line and each file of its source
        /// folder (path there, content).</summary>
        public Dictionary<string, (string Args, Dictionary<string, string> Files)> Packed { get; } = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>The size column of ba2 list, which sf-mod-check writes in the current culture.</summary>
        public string SizeText { get; set; } = "1,234";

        /// <summary>A made-up .ba2 at the relative path holding the files (name, content).</summary>
        public string Archive(string relative, params (string Name, string Content)[] files)
        {
            var full = T.File(relative, "made-up ba2");
            Archives[full] = files.ToDictionary(f => f.Name.ToLowerInvariant(), f => f.Content);
            return full;
        }

        /// <summary>Makes dist\MyMod.esm a real plugin header with these masters.</summary>
        public void Masters(params string[] masters) => File.WriteAllBytes(Mod("dist", "MyMod.esm"), Tes4(masters));

        ProcessResult Ba2(List<string> a)
        {
            Listed.Add(a[2]);
            if (!Archives.TryGetValue(a[2], out var files)) return new ProcessResult(2, "RESULT: CANNOT READ (not an archive)");
            if (a[1] == "list")
            {
                var prefix = a[3].TrimEnd('*').Replace('\\', '/').ToLowerInvariant();
                var hits = files.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList();
                return hits.Count == 0 ? new ProcessResult(1, "RESULT: NOT FOUND")
                    : new ProcessResult(0, string.Join("\n", hits.Select(h => $"{SizeText,14}  stored   {h}")));
            }
            Assert.Equal("extract", a[1]);
            var to = Path.Combine(a[a.IndexOf("--out") + 1], a[3].Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.WriteAllText(to, files[a[3]]);
            return new ProcessResult(0, "RESULT: OK (wrote 1 of 1 files)");
        }

        ProcessResult Exec(string exe, string args, string workDir)
        {
            var a = Split(args);
            switch (Path.GetFileNameWithoutExtension(exe))
            {
                case "sf-mod-check":
                    if (CheckerExit != 0) return new ProcessResult(CheckerExit, "RESULT: CANNOT CHECK (a missing master)");
                    if (a[0] == "ba2") return Ba2(a);
                    Assert.Equal("voice-lines", a[0]);
                    Assert.Contains("--utf8", a);
                    File.WriteAllText(a[a.IndexOf("--out") + 1], PluginTsv.TryGetValue(Path.GetFileName(a[1]), out var other) ? other : Tsv);
                    return new ProcessResult(0, "RESULT: 2 rows");
                case "WwiseConsole":
                    Assert.Equal("convert-external-source", a[0]);
                    var sources = File.ReadAllText(a[a.IndexOf("--source-file") + 1]);
                    WwiseSources.Add(sources);
                    var root = Regex.Match(sources, "Root=\"([^\"]+)\"").Groups[1].Value;
                    // every name after --platform up to the next option, as the real one takes them; one output
                    // subfolder per platform
                    var platforms = a.Skip(a.IndexOf("--platform") + 1).TakeWhile(x => !x.StartsWith("--", StringComparison.Ordinal)).ToList();
                    Platforms.Add(string.Join(" ", platforms));
                    foreach (Match m in Regex.Matches(sources, "Path=\"([^\"]+)\" Conversion=\"[^\"]+\" Destination=\"([^\"]+)\""))
                        foreach (var platform in platforms)
                        {
                            var to = Path.Combine(a[a.IndexOf("--output") + 1], platform, m.Groups[2].Value.Replace('\\', Path.DirectorySeparatorChar));
                            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                            // the real WwiseConsole is a Windows program and reads a backslash in Path as a folder
                            // break, as the console step writes it; this fake does the same on Linux
                            var source = File.ReadAllText(Path.Combine(root, m.Groups[1].Value.Replace('\\', Path.DirectorySeparatorChar)));
                            if (platform == "Windows") File.WriteAllText(to, "wem of " + source);
                            else File.WriteAllBytes(to, Riff(ConsoleTag, $"{platform} wem of {source}"));
                        }
                    return new ProcessResult(0, "Conversion done");
                case "vgmstream-cli":
                    Decoded.Add(a[^1]);
                    File.WriteAllText(a[a.IndexOf("-o") + 1], "wav of " + File.ReadAllText(a[^1]));
                    return new ProcessResult(0, "metadata from: Audiokinetic Wwise RIFF header");
                case "LipGenerator":
                    LipArgs.Add(args);
                    var name = Regex.Match(args, "-OutputFileName:(\\S+)").Groups[1].Value;
                    File.WriteAllText(Path.Combine(workDir, name), "lips of " + a[1]);
                    return new ProcessResult(0, "");
                case "ffxc":
                    var outDir = a.First(x => x.StartsWith("-o=", StringComparison.Ordinal))[3..];
                    foreach (Match m in Regex.Matches(File.ReadAllText(a[^1]), "- ([0-9A-F]{8})\\.animset"))
                    {
                        var to = Path.Combine(outDir, "StarfieldHumanFemale", "x86", m.Groups[1].Value + "_group", m.Groups[1].Value + ".ffxanim");
                        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                        File.WriteAllText(to, File.ReadAllText(Path.Combine(workDir, m.Groups[1].Value + ".animset")));
                    }
                    return new ProcessResult(0, "1 succeeded");
                case "Archive2":
                    var c = Regex.Match(args, "\"-c=(?<q>[^\"]+)\"|(?<![\"\\S])-c=(?<b>\\S+)");
                    var ba2 = c.Groups["q"].Success ? c.Groups["q"].Value : c.Groups["b"].Value;
                    // what it packed: every file under the source folder, by its path there
                    Packed[Path.GetFileName(ba2)] = (args, Directory.GetFiles(a[0], "*", SearchOption.AllDirectories)
                        .ToDictionary(f => Path.GetRelativePath(a[0], f).Replace('/', '\\'), f => System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(f)), StringComparer.OrdinalIgnoreCase));
                    File.WriteAllText(ba2, SfModBuild.Tests.Fake.Ba2("made-up ba2"));
                    return new ProcessResult(0, "");
            }
            return new ProcessResult(3, "unexpected program " + exe);
        }

        public int Run(out string output, params string[] more)
        {
            var sw = new StringWriter();
            var code = App.Run(new[] { "voice", Sfmod, "--game", Game }.Concat(more).ToArray(), Env, sw);
            output = sw.ToString();
            return code;
        }

        public int Ran(string program) => Env.Execs.Count(e => Path.GetFileNameWithoutExtension(e.Exe) == program);

        public void Dispose() => T.Dispose();
    }

    [Fact]
    public void MakesTheWemAndLipFileOfEveryLineWithAWav()
    {
        using var r = new Rig();
        Assert.Equal(0, r.Run(out var o));
        Assert.Contains("RESULT: OK, 2 voice line(s)", o);
        Assert.Equal("wem of wav one", File.ReadAllText(r.Data("npcfmyvoice", "0001A2B3.wem")));
        Assert.True(File.Exists(r.Data("npcfmyvoice", "0001A2B3.ffxanim")));
        Assert.True(File.Exists(r.Data("npcfmyvoice", "0001A2B4.ffxanim")));
        // one Wwise run for all lines, with the voice conversion, from a copy of the Creation Kit's project
        Assert.Equal(1, r.Ran("WwiseConsole"));
        Assert.Contains("Conversion=\"Voice Conversion\"", r.WwiseSources[0]);
        Assert.True(File.Exists(r.Mod(".build", "voice", "wwise", "Starfield", "Starfield.wproj")));
        Assert.True(File.Exists(r.Mod(".build", "voice", "wwise", "Starfield", "Conversion Settings", "Default Work Unit.wwu")));
        // the text's quotes don't reach LipGenerator's command line as quotes
        Assert.Contains(r.LipArgs, a => a.Contains("She said 'run'."));
        Assert.Contains("StarfieldHumanFemale.facefx", r.LipArgs[0]);
    }

    [Fact]
    public void ASecondRunWithNothingChangedNeedsNoWwise()
    {
        using var r = new Rig();
        Assert.Equal(0, r.Run(out _));
        r.Env.Vars.Remove("WWISEROOT");
        r.Env.Execs.Clear();
        Assert.Equal(0, r.Run(out var o));
        Assert.Contains("0 to make, 2 unchanged", o);
        Assert.Equal(0, r.Ran("WwiseConsole") + r.Ran("LipGenerator") + r.Ran("ffxc"));
    }

    [Fact]
    public void AChangedWavOrTextIsMadeAgain()
    {
        using var r = new Rig();
        Assert.Equal(0, r.Run(out _));
        r.Wav("npcfmyvoice", "0001A2B3", "wav one, new take");
        r.Tsv = r.Tsv.Replace("Hello there.", "Hello there!").Replace("Hello", "Hello");
        Assert.Equal(0, r.Run(out var o));
        Assert.Contains("1 to make, 1 unchanged", o);
        Assert.Single(Regex.Matches(r.WwiseSources[1], "<Source "));
        Assert.Equal("wem of wav one, new take", File.ReadAllText(r.Data("npcfmyvoice", "0001A2B3.wem")));
    }

    /// <summary>Runs the step with a LipGenerator that fails for one line, then puts the working one back.</summary>
    static void FailsAtTheLipsOf(Rig r, string file, params string[] more)
    {
        var real = r.Env.ExecResult!;
        r.Env.ExecResult = (exe, args, dir) =>
            Path.GetFileNameWithoutExtension(exe) == "LipGenerator" && args.Contains(file) ? new ProcessResult(1, "can't read the wav") : real(exe, args, dir);
        Assert.Equal(ExitCodes.Failed, r.Run(out var o, more));
        Assert.Contains("RESULT: FAILED, LipGenerator made no animation set for", o);
        r.Env.ExecResult = real;
    }

    // 0.12.0 (the voice cache CRIT): a failed run had already put new files in voice.out\data while cache.json still
    // named the old ones, so undoing the change made the next run call the line unchanged and ship the rejected file
    [Fact]
    public void AWavPutBackAfterAFailedLipRunIsMadeAgain()
    {
        using var r = new Rig();
        Assert.Equal(0, r.Run(out _));
        r.Wav("npcfmyvoice", "0001A2B3", "a bad take");
        FailsAtTheLipsOf(r, "0001A2B3");
        r.Wav("npcfmyvoice", "0001A2B3", "wav one");
        Assert.Equal(0, r.Run(out var o));
        Assert.Equal("wem of wav one", File.ReadAllText(r.Data("npcfmyvoice", "0001A2B3.wem")));
        // only that line: the failed run didn't touch the other one
        Assert.Contains("1 to make, 1 unchanged", o);
    }

    [Fact]
    public void ASpokenTextTakenOutAfterAFailedRunLeavesNoLipFileOfItsWords()
    {
        // two voice types: the first one's lip files are in place when the second one's fail
        using var r = new Rig(SpokenJson("{ }"));
        r.Tsv += Row("npcfother", "0001A2B5", "Goodbye.");
        r.Wav("npcfother", "0001A2B5", "wav three");
        Assert.Equal(0, r.Run(out _));
        File.WriteAllText(r.Sfmod, SpokenJson("""{ "npcfmyvoice/0001A2B3": "The wrong words." }"""));
        r.Wav("npcfother", "0001A2B5", "a bad take");
        FailsAtTheLipsOf(r, "0001A2B5");
        Assert.Equal("lips of The wrong words.", File.ReadAllText(r.Data("npcfmyvoice", "0001A2B3.ffxanim")));
        File.WriteAllText(r.Sfmod, SpokenJson("{ }"));
        r.Wav("npcfother", "0001A2B5", "wav three");
        Assert.Equal(0, r.Run(out var o));
        Assert.Equal("lips of Hello there.", File.ReadAllText(r.Data("npcfmyvoice", "0001A2B3.ffxanim")));
        Assert.Equal("wem of wav three", File.ReadAllText(r.Data("npcfother", "0001A2B5.wem")));
        Assert.Contains("2 to make, 1 unchanged", o);
    }

    [Fact]
    public void AWavPutBackAfterAFailedRunReplacesTheReusedCopy()
    {
        using var r = new Rig(ReuseJson);
        var masters = r.T.Dir("masters");
        r.Archive(Path.Combine("masters", "HelperCrew - Main.ba2"),
            Voiced("HelperCrew.esm", "npcfmyvoice", "0001A2B3", ".wem", "her recording"), Voiced("HelperCrew.esm", "npcfmyvoice", "0001A2B3", ".ffxanim", "her lips"));
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        File.Delete(r.Mod("Voice", "npcfmyvoice", "0001A2B3.wav"));
        r.Wav("npcfmyvoice", "0001A2B4", "a bad take");
        FailsAtTheLipsOf(r, "0001A2B4", "--masters-dir", masters);
        Assert.Equal("her recording", File.ReadAllText(r.Data("npcfmyvoice", "0001A2B3.wem")));
        r.Wav("npcfmyvoice", "0001A2B3", "wav one");
        r.Wav("npcfmyvoice", "0001A2B4", "wav two");
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        Assert.Equal("wem of wav one", File.ReadAllText(r.Data("npcfmyvoice", "0001A2B3.wem")));
        Assert.Equal("lips of Hello there.", File.ReadAllText(r.Data("npcfmyvoice", "0001A2B3.ffxanim")));
    }

    [Fact]
    public void MissingAndExtraWavsAreWarningsAndOldFilesAreDeleted()
    {
        using var r = new Rig();
        r.Tsv += Row("npcfmyvoice", "0001A2B5", "No take yet.");
        r.Wav("npcfmyvoice", "00FFFFFF", "a stray take");
        r.T.File(Path.Combine("mod", ".build", "voice", "data", "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "00000001.wem"), "left from an old build");
        Assert.Equal(0, r.Run(out var o));
        Assert.Contains("WARNING  1 line(s) have no WAV", o);
        Assert.Contains("npcfmyvoice\\0001A2B5", o);
        Assert.Contains("WARNING  1 WAV(s)", o);
        Assert.Contains("npcfmyvoice\\00FFFFFF", o);
        Assert.False(File.Exists(r.Data("npcfmyvoice", "00000001.wem")));
        Assert.Contains("1 old file(s) deleted", o);
    }

    [Fact]
    public void ALineAlreadyInTheAssetsNeedsNoWav()
    {
        using var r = new Rig(Json.Replace("\"voice\"", "\"assets\": { \"source\": \"Assets\" }, \"voice\""));
        r.T.File(Path.Combine("mod", "Assets", "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "0001A2B5.wem"), "an old recording");
        r.Tsv += Row("npcfmyvoice", "0001A2B5", "Recorded long ago.");
        Assert.Equal(0, r.Run(out var o));
        Assert.DoesNotContain("have no WAV", o);
        Assert.Contains("1 already in assets.source", o);
    }

    [Fact]
    public void FacesNoneMakesNoLipFileAndAnUnknownSexIsAWarning()
    {
        using var r = new Rig(Json.Replace("\"source\": \"Voice\"", "\"source\": \"Voice\", \"faces\": { \"robotvoice\": \"none\" }"));
        r.Tsv = Header + Row("robotvoice", "00000010", "Beep.", sex: "") + Row("oddvoice", "00000011", "Hm.", sex: "");
        r.Wav("robotvoice", "00000010", "beep");
        r.Wav("oddvoice", "00000011", "hm");
        Assert.Equal(0, r.Run(out var o));
        Assert.Contains("the voice type oddvoice has no known sex", o);
        Assert.DoesNotContain("robotvoice has no known sex", o);
        Assert.Equal(0, r.Ran("LipGenerator"));
        Assert.True(File.Exists(r.Data("robotvoice", "00000010.wem")));
        Assert.False(File.Exists(r.Data("robotvoice", "00000010.ffxanim")));
    }

    [Fact]
    public void ALineWithNoTextGetsItsWemButNoLipFile()
    {
        using var r = new Rig();
        r.Tsv += Row("npcfmyvoice", "0001A2B5", "");
        r.Wav("npcfmyvoice", "0001A2B5", "a sigh");
        Assert.Equal(0, r.Run(out var o));
        Assert.Contains("WARNING  1 line(s) have no text", o);
        Assert.DoesNotContain("match no line", o);
        Assert.Equal("wem of a sigh", File.ReadAllText(r.Data("npcfmyvoice", "0001A2B5.wem")));
        Assert.False(File.Exists(r.Data("npcfmyvoice", "0001A2B5.ffxanim")));
        Assert.True(File.Exists(r.Data("npcfmyvoice", "0001A2B3.ffxanim")));
        Assert.Equal(2, r.Ran("LipGenerator"));
        Assert.Contains("3 voice line(s)", o);
        Assert.Contains("2 with a lip file", o);
        // a rerun keeps it as unchanged
        Assert.Equal(0, r.Run(out o));
        Assert.Contains("0 to make, 3 unchanged", o);
        Assert.True(File.Exists(r.Data("npcfmyvoice", "0001A2B5.wem")));
    }

    [Fact]
    public void AMaleVoiceUsesTheMaleFaceSet()
    {
        using var r = new Rig();
        r.Tsv = Header + Row("npcmvoice", "00000020", "Hey.", sex: "male");
        r.Wav("npcmvoice", "00000020", "hey");
        Assert.Equal(0, r.Run(out _));
        Assert.Contains("StarfieldHumanMale.facefx", r.LipArgs.Single());
    }

    [Fact]
    public void NoWwiseIsASetupError()
    {
        using var r = new Rig();
        r.Env.Vars.Remove("WWISEROOT");
        Assert.Equal(2, r.Run(out var o));
        Assert.Contains("RESULT: CANNOT MAKE VOICE (Audiokinetic Wwise wasn't found", o);
        Assert.Contains("--wwise", o);
    }

    [Fact]
    public void AFailedListStopsTheStep()
    {
        using var r = new Rig { CheckerExit = 2 };
        Assert.Equal(2, r.Run(out var o));
        Assert.Contains("voice-lines needs sf-mod-check 0.21.0 or later", o);
        Assert.Equal(0, r.Ran("WwiseConsole"));
    }

    [Fact]
    public void NoPluginInDistSaysToBuildItFirst()
    {
        using var r = new Rig();
        File.Delete(r.Mod("dist", "MyMod.esm"));
        Assert.Equal(2, r.Run(out var o));
        Assert.Contains("run sf-mod-build plugin first", o);
    }

    [Fact]
    public void WwiseThatMakesNoWemFails()
    {
        using var r = new Rig();
        var real = r.Env.ExecResult;
        r.Env.ExecResult = (exe, args, wd) => Path.GetFileNameWithoutExtension(exe) == "WwiseConsole" ? new ProcessResult(1, "error: license") : real(exe, args, wd);
        Assert.Equal(1, r.Run(out var o));
        Assert.Contains("RESULT: FAILED, Wwise made no .wem for 2 line(s)", o);
        Assert.Contains("error: license", o);
    }

    [Fact]
    public void ThePackStepPutsTheVoiceFilesInMainUncompressed()
    {
        using var r = new Rig();
        Assert.Equal(0, r.Run(out _));
        var sw = new StringWriter();
        Assert.Equal(0, App.Run(new[] { "pack", r.Sfmod, "--game", r.Game }, r.Env, sw));
        var archive = r.Env.Execs.Last(e => Path.GetFileNameWithoutExtension(e.Exe) == "Archive2");
        Assert.Contains("MyMod - Main.ba2", archive.Arguments);
        Assert.Contains("-compression=None", archive.Arguments);
        Assert.True(File.Exists(r.Mod(".build", "stage", "pack", "main", "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "0001A2B3.wem")));
        Assert.Contains("staged   4 voice and lip file(s)", sw.ToString());
    }

    [Fact]
    public void ParseListReadsQuotedFieldsAndSkipsRowsThatWouldBeBadPaths()
    {
        var text = Header + "npcfa\t0000000A\t\"Say \"\"hi\"\"\tnow\"\tHappy\t\tfemale\tx\ty\t1\r\n"
                   + Row("..\\evil", "0000000B", "x") + Row("npcfa", "12345", "short number") + Row("npcfa", "0000000C", "");
        var lines = Voice.ParseList(text, out var error, out var skipped)!;
        Assert.Null(error);
        Assert.Equal(2, lines.Count);   // the row with no text stays: it still needs its .wem
        var one = lines[0];
        Assert.Equal("Say \"hi\"\tnow", one.Text);
        Assert.Equal("female", one.Sex);
        Assert.Equal("", lines[1].Text);
        Assert.Equal(2, skipped.Count);
        Assert.Null(Voice.ParseList("VOICE TYPE\tFILENAME\r\n", out error, out _));
        Assert.Contains("RESPONSE TEXT", error);
    }

    [Fact]
    public void VoiceClonersFolderInOtherLetterCaseIsFound()
    {
        using var t = new TempDir();
        var deep = t.Dir(Path.Combine("output", "sound", "voice", "mymod.esm"));
        // on Linux the folders are matched ignoring letter case; Windows already does
        Assert.Equal(deep, Voice.WavRoot(Path.Combine(t.Path, "output"), "MyMod.esm"), ignoreCase: true);
    }

    [Fact]
    public void VoiceClonersWholeOutputFolderWorksAsTheSource()
    {
        using var t = new TempDir();
        var deep = t.Dir(Path.Combine("output", "Sound", "Voice", "MyMod.esm"));
        Assert.Equal(deep, Voice.WavRoot(Path.Combine(t.Path, "output"), "MyMod.esm"));
        Assert.Equal(Path.Combine(t.Path, "other"), Voice.WavRoot(Path.Combine(t.Path, "other"), "MyMod.esm"));
    }

    [Fact]
    public void FindWwisePrefersVersion2021Point1()
    {
        using var t = new TempDir();
        foreach (var v in new[] { "Wwise2021.1.9.7847", "Wwise2021.1.14.8108", "Wwise2023.1.0.8367" })
            t.File(Path.Combine("Audiokinetic", v, "Authoring", "x64", "Release", "bin", "WwiseConsole.exe"));
        var env = new FakeHostEnv();
        env.Drives.Add(t.Path + Path.DirectorySeparatorChar);
        var found = Voice.FindWwise(null, env, out _)!;
        Assert.Contains("Wwise2021.1.14.8108", found);
        Assert.Equal(new Version(2021, 1, 14, 8108), Voice.WwiseVersion(found));
    }

    [Theory]
    [InlineData("\"voice\": { \"source\": \"Voice\", \"out\": \"dist/voice\" }, \"x\": 1,", "voice.out")]
    [InlineData("\"voice\": { \"source\": \"Voice\", \"faces\": { \"npcfa\": \"robot\" } }, \"x\": 1,", "isn't \"female\", \"male\" or \"none\"")]
    [InlineData("\"voice\": { \"source\": \"NoSuchFolder\" }, \"x\": 1,", "isn't there")]
    [InlineData("\"voice\": { \"source\": \"Voice\", \"wwiseProject\": \"Voice\" }, \"x\": 1,", "holds no .wproj")]
    [InlineData("\"assets\": { \"source\": \"Voice\" },", "could be deleted or shipped")]
    [InlineData("\"assets\": { \"source\": \"Voice/npcfa\" },", "could be deleted or shipped")]
    [InlineData("\"stage\": \"Voice\",", "could be deleted or shipped")]
    [InlineData("\"stage\": \"Voice/npcfa\",", "could be deleted or shipped")]
    [InlineData("\"archives\": [ { \"suffix\": \"Voices\", \"source\": \"Voice\" } ],", "could be deleted or shipped")]
    [InlineData("\"archives\": [ { \"suffix\": \"Voices\", \"source\": \"Voice/npcfa\" } ],", "could be deleted or shipped")]
    public void BadVoiceSectionsAreProblems(string insert, string expected)
    {
        using var t = new TempDir();
        t.File(Path.Combine("Original", "MyMod.esm"));
        t.File(Path.Combine("Voice", "npcfa", "00000001.wav"));
        // an inserted voice section replaces the default one (the "x" field is then a known-field error we ignore)
        var json = insert.StartsWith("\"voice\"", StringComparison.Ordinal)
            ? Json.Replace("\"voice\": { \"source\": \"Voice\" }", insert.TrimEnd(',').Replace(", \"x\": 1", ""))
            : Json.Replace("{\n  \"plugin\"", "{\n  " + insert + "\n  \"plugin\"").Replace("{\r\n  \"plugin\"", "{\r\n  " + insert + "\r\n  \"plugin\"");
        var problems = new List<ProjectProblem>();
        Assert.Null(SfModProject.Load(t.File("sfmod.json", json), problems));
        Assert.Contains(problems, x => !x.IsWarning && (x.Problem + x.Field).Contains(expected));
    }

    [Fact]
    public void AVoiceTypeWithOnlyLinesWithoutTextGetsNoSexWarning()
    {
        using var r = new Rig();
        r.Tsv = Header + Row("oddvoice", "00000012", "", sex: "");
        r.Wav("oddvoice", "00000012", "a laugh");
        Assert.Equal(0, r.Run(out var o));
        Assert.DoesNotContain("no known sex", o);
        Assert.Contains("1 line(s) have no text", o);
        Assert.True(File.Exists(r.Data("oddvoice", "00000012.wem")));
        Assert.Equal(0, r.Ran("LipGenerator"));
    }

    [Fact]
    public void ValidateShowsTheVoiceSection()
    {
        using var r = new Rig();
        var sw = new StringWriter();
        Assert.Equal(0, App.Run(new[] { "validate", r.Sfmod }, r.Env, sw));
        Assert.Contains("voice:    WAVs from", sw.ToString());
        Assert.Contains("2 line WAV(s)", sw.ToString());
    }

    // ---- 0.7.0: lines another plugin owns (reuse and replace) and one source per path ----

    const string ReuseJson = """
        {
          "plugin": "MyMod.esm",
          "version": "0.1.0",
          "builder": { "prebuilt": "Original/MyMod.esm" },
          "voice": { "source": "Voice", "reuse": [ { "from": "HelperCrew.esm" } ] }
        }
        """;

    static (string, string) Voiced(string plugin, string vt, string file, string ext, string content) =>
        ($"sound/voice/{plugin.ToLowerInvariant()}/{vt}/{file.ToLowerInvariant()}{ext}", content);

    [Fact]
    public void ReuseCopiesTheRecordingWithTheSameNumberFromAMastersArchive()
    {
        using var r = new Rig(ReuseJson);
        r.Tsv += Row("npcfmyvoice", "0001A2B5", "An old line, said again.");
        var masters = r.T.Dir("masters");
        r.Archive(Path.Combine("masters", "HelperCrew - Main.ba2"),
            Voiced("HelperCrew.esm", "npcfmyvoice", "0001A2B5", ".wem", "her recording"), Voiced("HelperCrew.esm", "npcfmyvoice", "0001A2B5", ".ffxanim", "her lips"));
        Assert.Equal(0, r.Run(out var o, "--masters-dir", masters));
        Assert.DoesNotContain("stay silent", o);
        Assert.Contains("1 reused", o);
        Assert.Contains("RESULT: OK, 3 voice line(s)", o);
        Assert.Equal("her recording", File.ReadAllText(r.Data("npcfmyvoice", "0001A2B5.wem")));
        Assert.Equal("her lips", File.ReadAllText(r.Data("npcfmyvoice", "0001A2B5.ffxanim")));
        // only the two lines with WAVs went through Wwise
        Assert.Equal(2, Regex.Matches(r.WwiseSources.Single(), "<Source ").Count);
        // a rerun copies it again and keeps it; pack puts all six files in Main
        Assert.Equal(0, r.Run(out o, "--masters-dir", masters));
        Assert.True(File.Exists(r.Data("npcfmyvoice", "0001A2B5.wem")));
        var sw = new StringWriter();
        Assert.Equal(0, App.Run(new[] { "pack", r.Sfmod, "--game", r.Game }, r.Env, sw));
        Assert.Contains("staged   6 voice and lip file(s)", sw.ToString());
    }

    [Theory]
    [InlineData("12 345")] // fr-FR
    [InlineData("12 345")] // sv-SE, ru-RU
    [InlineData("12’345")] // de-CH
    [InlineData("12 345")]
    public void ReuseReadsTheArchiveListInAnyCultureSizeFormat(string size)
    {
        using var r = new Rig(ReuseJson);
        r.SizeText = size;
        r.Tsv += Row("npcfmyvoice", "0001A2B5", "An old line, said again.");
        var masters = r.T.Dir("masters");
        r.Archive(Path.Combine("masters", "HelperCrew - Main.ba2"), Voiced("HelperCrew.esm", "npcfmyvoice", "0001A2B5", ".wem", "her recording"));
        Assert.Equal(0, r.Run(out var o, "--masters-dir", masters));
        Assert.Contains("1 reused", o);
        Assert.Equal("her recording", File.ReadAllText(r.Data("npcfmyvoice", "0001A2B5.wem")));
    }

    [Fact]
    public void ReuseLooksInSourcesFirstThenLooseThenThePatchArchiveAndSkipsOtherLanguagesAndTextures()
    {
        using var r = new Rig(ReuseJson.Replace("{ \"from\": \"HelperCrew.esm\" }", "{ \"from\": \"HelperCrew.esm\", \"sources\": [\"../extra\"] }"));
        r.Tsv = Header + Row("npcfmyvoice", "00000001", "One.") + Row("npcfmyvoice", "00000002", "Two.") + Row("npcfmyvoice", "00000003", "Three.") + Row("npcfmyvoice", "00000004", "Four.");
        r.Wav("npcfmyvoice", "0001A2B3", "x");   // the default WAVs now match no line
        // 1: in the entry's own source folder (loose) and in Data: the source wins
        r.T.File(Path.Combine("extra", "Sound", "Voice", "HelperCrew.esm", "npcfmyvoice", "00000001.wem"), "from sources");
        r.T.File(Path.Combine("game", "Data", "Sound", "Voice", "HelperCrew.esm", "npcfmyvoice", "00000001.wem"), "from data, loose");
        // 2: loose in Data wins over Data's archives
        r.T.File(Path.Combine("game", "Data", "Sound", "Voice", "HelperCrew.esm", "npcfmyvoice", "00000002.wem"), "loose two");
        // 3: in both voice archives: the Patch archive wins; its lip file is only in Voices01
        r.Archive(Path.Combine("game", "Data", "HelperCrew - Voices01.ba2"),
            Voiced("HelperCrew.esm", "npcfmyvoice", "00000002", ".wem", "archived two"),
            Voiced("HelperCrew.esm", "npcfmyvoice", "00000003", ".wem", "old three"), Voiced("HelperCrew.esm", "npcfmyvoice", "00000003", ".ffxanim", "lips three"));
        r.Archive(Path.Combine("game", "Data", "HelperCrew - VoicesPatch.ba2"), Voiced("HelperCrew.esm", "npcfmyvoice", "00000003", ".wem", "patched three"));
        // 4: only in another language's archive: not used
        var german = r.Archive(Path.Combine("game", "Data", "HelperCrew - Voices_de.ba2"), Voiced("HelperCrew.esm", "npcfmyvoice", "00000004", ".wem", "vier"));
        var textures = r.Archive(Path.Combine("game", "Data", "HelperCrew - Textures.ba2"));
        Assert.Equal(0, r.Run(out var o));
        Assert.Equal("from sources", File.ReadAllText(r.Data("npcfmyvoice", "00000001.wem")));
        Assert.Equal("loose two", File.ReadAllText(r.Data("npcfmyvoice", "00000002.wem")));
        Assert.Equal("patched three", File.ReadAllText(r.Data("npcfmyvoice", "00000003.wem")));
        Assert.Equal("lips three", File.ReadAllText(r.Data("npcfmyvoice", "00000003.ffxanim")));
        Assert.False(File.Exists(r.Data("npcfmyvoice", "00000004.wem")));
        Assert.DoesNotContain(german, r.Listed);
        Assert.DoesNotContain(textures, r.Listed);
        // line 4 has nothing anywhere: silent, as a line with no WAV; lines 1 and 2 have no lip file: a warning
        Assert.Contains("1 line(s) have no WAV", o);
        Assert.Contains("npcfmyvoice\\00000004", o);
        Assert.Contains("WARNING  2 reused line(s) have no lip file", o);
        Assert.Equal(0, r.Ran("WwiseConsole"));
    }

    /// <summary>0.7.0 code-review round 2: Main_xbox and Main_ps sort ahead of Main, and their audio isn't PC audio.</summary>
    [Fact]
    public void ReuseSkipsConsoleArchives()
    {
        using var r = new Rig(ReuseJson);
        r.Tsv += Row("npcfmyvoice", "0001A2B5", "Five.");
        r.Archive(Path.Combine("game", "Data", "HelperCrew - Main.ba2"), Voiced("HelperCrew.esm", "npcfmyvoice", "0001A2B5", ".wem", "pc five"));
        var xbox = r.Archive(Path.Combine("game", "Data", "HelperCrew - Main_xbox.ba2"), Voiced("HelperCrew.esm", "npcfmyvoice", "0001A2B5", ".wem", "xbox five"));
        var ps = r.Archive(Path.Combine("game", "Data", "HelperCrew - Voices_en_ps.ba2"), Voiced("HelperCrew.esm", "npcfmyvoice", "0001A2B5", ".wem", "ps five"));
        Assert.Equal(0, r.Run(out var o));
        Assert.Equal("pc five", File.ReadAllText(r.Data("npcfmyvoice", "0001A2B5.wem")));
        Assert.DoesNotContain(xbox, r.Listed);
        Assert.DoesNotContain(ps, r.Listed);
    }

    [Fact]
    public void TheFirstReusePluginThatHasTheFileWinsAndAWavWinsOverReuse()
    {
        using var r = new Rig(ReuseJson.Replace("{ \"from\": \"HelperCrew.esm\" }", "{ \"from\": \"HelperCrew.esm\" }, { \"from\": \"Starfield.esm\" }"));
        r.Tsv += Row("npcfmyvoice", "0001A2B5", "Five.") + Row("npcfmyvoice", "0001A2B6", "Six.");
        r.Archive(Path.Combine("game", "Data", "HelperCrew - Main.ba2"),
            Voiced("HelperCrew.esm", "npcfmyvoice", "0001A2B5", ".wem", "helper five"), Voiced("HelperCrew.esm", "npcfmyvoice", "0001A2B3", ".wem", "helper three"));
        r.Archive(Path.Combine("game", "Data", "Starfield - Voices01.ba2"),
            Voiced("Starfield.esm", "npcfmyvoice", "0001A2B5", ".wem", "vanilla five"), Voiced("Starfield.esm", "npcfmyvoice", "0001A2B6", ".wem", "vanilla six"));
        Assert.Equal(0, r.Run(out var o));
        Assert.Equal("helper five", File.ReadAllText(r.Data("npcfmyvoice", "0001A2B5.wem")));
        Assert.Equal("vanilla six", File.ReadAllText(r.Data("npcfmyvoice", "0001A2B6.wem")));
        Assert.Equal("wem of wav one", File.ReadAllText(r.Data("npcfmyvoice", "0001A2B3.wem")));
        Assert.Contains("2 reused", o);
    }

    [Fact]
    public void ValidateNamesTheWwiseProjectWhenWavsAreConverted()
    {
        using var r = new Rig();
        var sw = new StringWriter();
        Assert.Equal(0, App.Run(new[] { "validate", r.Sfmod }, r.Env, sw));
        Assert.Contains("Wwise project", sw.ToString());
    }

    /// <summary>Makes <paramref name="link"/> a symlink to <paramref name="target"/>, or a junction on Windows
    /// without admin or Developer Mode (as the dist and stage link tests do).</summary>
    internal static void MakeLink(string link, string target) => Link(link, target);

    static void Link(string link, string target)
    {
        try { Directory.CreateSymbolicLink(link, target); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!OperatingSystem.IsWindows()) throw;
            var mk = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
            mk.WaitForExit();
            Assert.True(new DirectoryInfo(link).LinkTarget != null, "mklink /J failed");
        }
    }

    // 0.7.2 (C2): the voice step deletes its old files under voice.out, so a link or junction there (above it, on it,
    // or on its data folder) must not lead those deletes out of the mod's folder
    [Theory]
    [InlineData(".build")]
    [InlineData(".build/voice")]
    [InlineData(".build/voice/data")]
    [InlineData(".build/voice/data/Sound")]
    public void VoiceOutThroughALinkIsRefusedAndNothingOutsideIsDeleted(string linked)
    {
        using var r = new Rig();
        var outside = Path.Combine(r.T.Path, "outside");
        var rel = Path.Combine(".build", "voice", "data", "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "00000001.wem");
        var linkedRel = linked.Replace('/', Path.DirectorySeparatorChar);
        // the file sits where the voice step's "old file" delete would reach it through the link
        var victim = Path.Combine(outside, Path.GetRelativePath(linkedRel, rel));
        Directory.CreateDirectory(Path.GetDirectoryName(victim)!);
        File.WriteAllText(victim, "not the mod's file");
        var link = r.Mod(linkedRel);
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        Link(link, outside);
        Assert.Equal(ExitCodes.BadInput, r.Run(out var o));
        Assert.Contains("RESULT: CANNOT MAKE VOICE (", o);
        // a junction on or inside data is already refused when the project loads on Windows (it can't be read
        // through), so only the refusal and the untouched file are checked there
        if (!linked.StartsWith(".build/voice/data") || !o.Contains("can't be read")) Assert.True(o.Contains("link or junction"), o);
        Assert.True(File.Exists(victim));
        Assert.Equal(0, r.Ran("sf-mod-check"));
    }

    // 0.7.2 (code review round 1): the old-file sweep walks all of voice.out\data, so a link deeper inside it
    // (data\Sound) is refused too. The project is loaded before the link is made, so the loader's own scan
    // can't be what refuses it.
    [Fact]
    public void ALinkDeepInsideVoiceOutDataIsRefused()
    {
        using var r = new Rig();
        var p = SfModProject.Load(r.Sfmod, new List<ProjectProblem>())!;
        var outside = Path.Combine(r.T.Path, "outside");
        Directory.CreateDirectory(outside);
        Directory.CreateDirectory(p.Voice!.Data);
        Link(Path.Combine(p.Voice.Data, "Sound"), outside);
        Assert.Contains("link or junction", Voice.UnsafeOut(p, p.Voice, new[] { r.Game }, out var fix));
        // code review round 2: the fix names the link inside data, not only a new voice.out
        Assert.StartsWith("remove the link or junction " + Path.Combine(p.Voice.Data, "Sound"), fix);
    }

    [Fact]
    public void VoiceOutInsideTheGameFolderIsRefused()
    {
        using var r = new Rig();
        var p = SfModProject.Load(r.Sfmod, new List<ProjectProblem>())!;
        Assert.Contains("game's folder", Voice.UnsafeOut(p, p.Voice!, new[] { p.Folder }));
        Assert.Null(Voice.UnsafeOut(p, p.Voice!, new[] { r.Game }));
    }

    [Fact]
    public void AWrongMastersDirIsCannotMakeVoice()
    {
        using var r = new Rig();
        Assert.Equal(ExitCodes.BadInput, r.Run(out var o, "--masters-dir", Path.Combine(r.T.Path, "no such folder")));
        Assert.Contains("RESULT: CANNOT MAKE VOICE (--masters-dir", o);
    }

    [Fact]
    public void AReuseOnlySectionNeedsNoWavFolder()
    {
        using var r = new Rig(ReuseJson.Replace("\"source\": \"Voice\", ", ""));
        r.Tsv = Header + Row("npcfmyvoice", "00000009", "Nine.");
        r.Archive(Path.Combine("game", "Data", "HelperCrew - Main.ba2"), Voiced("HelperCrew.esm", "npcfmyvoice", "00000009", ".wem", "nine"), Voiced("HelperCrew.esm", "npcfmyvoice", "00000009", ".ffxanim", "lips"));
        Assert.Equal(0, r.Run(out var o));
        Assert.Contains("RESULT: OK, 1 voice line(s)", o);
        Assert.Equal("nine", File.ReadAllText(r.Data("npcfmyvoice", "00000009.wem")));
        var sw = new StringWriter();
        Assert.Equal(0, App.Run(new[] { "validate", r.Sfmod }, r.Env, sw));
        Assert.Contains("voice:    no WAVs (reuse only)", sw.ToString());
        Assert.DoesNotContain("Wwise project", sw.ToString());
        Assert.Contains("reuse: lines with no WAV take HelperCrew.esm's recording", sw.ToString());
    }

    [Fact]
    public void AnArchiveTheCheckerCantReadStopsTheStep()
    {
        using var r = new Rig(ReuseJson);
        r.Tsv += Row("npcfmyvoice", "0001A2B5", "Five.");
        r.T.File(Path.Combine("game", "Data", "HelperCrew - Main.ba2"), "damaged");   // not in the made-up archives: the checker can't read it
        Assert.Equal(2, r.Run(out var o));
        Assert.Contains("RESULT: CANNOT MAKE VOICE (sf-mod-check ba2 list couldn't read", o);
    }

    const string ReplaceJson = """
        {
          "plugin": "MyMod.esm",
          "version": "0.1.0",
          "builder": { "prebuilt": "Original/MyMod.esm" },
          "voice": { "source": "Voice", "replace": [ "HelperCrew.esm" ] }
        }
        """;

    [Fact]
    public void ReplaceMakesNewFilesAtTheMastersPathsWithTheMastersText()
    {
        using var r = new Rig(ReplaceJson);
        r.Masters("Starfield.esm", "HelperCrew.esm");
        var masters = r.T.Dir("masters");
        r.T.File(Path.Combine("masters", "HelperCrew.esm"), "made-up master");
        // the master has a line with the same voice type and number as one of mine
        r.PluginTsv["HelperCrew.esm"] = Header + Row("npcfmyvoice", "0001A2B3", "Her words.") + Row("npcfmyvoice", "00000077", "Not replaced.");
        r.T.File(Path.Combine("mod", "Voice", "Sound", "Voice", "HelperCrew.esm", "npcfmyvoice", "0001A2B3.wav"), "new take of hers");
        r.T.File(Path.Combine("mod", "Voice", "Sound", "Voice", "HelperCrew.esm", "npcfmyvoice", "000000FF.wav"), "no such line");
        Assert.Equal(0, r.Run(out var o, "--masters-dir", masters));
        Assert.Contains("replace  HelperCrew.esm: 1 line(s) with a new recording (1 to make, 0 unchanged)", o);
        Assert.Contains("WARNING  1 WAV(s) in", o);
        Assert.Contains("match no line of HelperCrew.esm", o);
        var theirs = r.Mod(".build", "voice", "data", "Sound", "Voice", "HelperCrew.esm", "npcfmyvoice", "0001A2B3");
        Assert.Equal("wem of new take of hers", File.ReadAllText(theirs + ".wem"));
        Assert.True(File.Exists(theirs + ".ffxanim"));
        Assert.Equal("wem of wav one", File.ReadAllText(r.Data("npcfmyvoice", "0001A2B3.wem")));
        // one Wwise run per plugin folder, and LipGenerator got the master's words
        Assert.Equal(2, r.Ran("WwiseConsole"));
        Assert.Contains(r.LipArgs, a => a.Contains("Her words."));
        Assert.Contains("RESULT: OK, 3 voice line(s)", o);
        // nothing changed: a rerun makes nothing and keeps both
        r.Env.Execs.Clear();
        Assert.Equal(0, r.Run(out o, "--masters-dir", masters));
        Assert.Contains("0 to make, 1 unchanged", o);
        Assert.Equal(0, r.Ran("WwiseConsole"));
        Assert.True(File.Exists(theirs + ".wem"));
    }

    [Fact]
    public void ReplacingAPluginThatIsntAMasterIsRefused()
    {
        using var r = new Rig(ReplaceJson);
        r.Masters("Starfield.esm");
        r.T.File(Path.Combine("mod", "Voice", "Sound", "Voice", "HelperCrew.esm", "npcfmyvoice", "0001A2B3.wav"), "new take");
        Assert.Equal(2, r.Run(out var o));
        Assert.Contains("HelperCrew.esm is in voice.replace, but it isn't a master of MyMod.esm", o);
        Assert.Equal(0, r.Ran("WwiseConsole"));
    }

    [Fact]
    public void WavsForAPluginThatIsntMineOrReplacedAreAWarning()
    {
        using var r = new Rig();
        r.T.File(Path.Combine("mod", "Voice", "Sound", "Voice", "OtherMod.esm", "npcfmyvoice", "0001A2B3.wav"), "a stray take");
        Assert.Equal(0, r.Run(out var o));
        Assert.Contains("OtherMod.esm holds WAVs for a plugin that is neither MyMod.esm nor in voice.replace", o);
    }

    [Fact]
    public void ReadMastersReadsTheMastFields()
    {
        using var t = new TempDir();
        var plugin = t.File("Some.esm");
        File.WriteAllBytes(plugin, Tes4("Starfield.esm", "HelperCrew.esm"));
        Assert.Equal(new[] { "Starfield.esm", "HelperCrew.esm" }, Voice.ReadMasters(plugin, out _));
        File.WriteAllText(plugin, "not a plugin");
        Assert.Null(Voice.ReadMasters(plugin, out var why));
        Assert.Contains("TES4", why);
    }

    // Row 16: a .wem an archives source folder ships counts as shipped, and a WAV for a shipped line is refused
    const string ArchivesJson = """
        {
          "plugin": "MyMod.esm",
          "version": "0.1.0",
          "builder": { "prebuilt": "Original/MyMod.esm" },
          "archives": [ { "suffix": "Voices", "source": "Voices", "compression": "none" } ],
          "voice": { "source": "Voice" }
        }
        """;

    [Fact]
    public void ALineAnArchivesSourceShipsNeedsNoWav()
    {
        using var r = new Rig(ArchivesJson);
        r.T.File(Path.Combine("mod", "Voices", "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "0001A2B5.wem"), "an old recording");
        r.Tsv += Row("npcfmyvoice", "0001A2B5", "Recorded long ago.");
        Assert.Equal(0, r.Run(out var o));
        Assert.DoesNotContain("have no WAV", o);
        Assert.Contains("1 already in an archives source", o);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWavForALineThatIsAlreadyShippedIsRefusedBeforeWwise(bool archives)
    {
        using var r = new Rig(archives ? ArchivesJson : Json.Replace("\"voice\"", "\"assets\": { \"source\": \"Assets\" }, \"voice\""));
        r.T.File(Path.Combine("mod", archives ? "Voices" : "Assets", "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "0001A2B3.wem"), "an old recording");
        Assert.Equal(2, r.Run(out var o));
        Assert.Contains("RESULT: CANNOT MAKE VOICE (1 line(s) would have two sound files", o);
        Assert.Contains(archives ? "the archives source for \"MyMod - Voices.ba2\"" : "assets.source", o);
        Assert.Equal(0, r.Ran("WwiseConsole"));
    }

    [Fact]
    public void PackRefusesAVoiceFileThatAnArchivesSourceAlsoHas()
    {
        using var r = new Rig(ArchivesJson);
        r.T.File(Path.Combine("mod", "Voices", "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "0001A2B5.wem"), "another line");
        Assert.Equal(0, r.Run(out _));
        // a step after voice puts the same file in the archives source
        r.T.File(Path.Combine("mod", "Voices", "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "0001A2B3.wem"), "a second copy");
        var sw = new StringWriter();
        Assert.Equal(2, App.Run(new[] { "pack", r.Sfmod, "--game", r.Game }, r.Env, sw));
        Assert.Contains("the voice step also made", sw.ToString());
    }

    [Theory]
    [InlineData("\"reuse\": [ { \"from\": \"Helper\" } ]", "isn't a plugin file name")]
    [InlineData("\"reuse\": [ { \"from\": \"Data/Helper.esm\" } ]", "isn't a plugin file name")]
    [InlineData("\"reuse\": [ { \"from\": \"MyMod.esm\" } ]", "is this mod's own plugin")]
    [InlineData("\"reuse\": [ { \"from\": \"A.esm\" }, { \"from\": \"a.esm\" } ]", "in the reuse list twice")]
    [InlineData("\"reuse\": [ { \"from\": \"A.esm\", \"sources\": [\"NoSuchFolder\"] } ]", "isn't there")]
    [InlineData("\"reuse\": [ { \"from\": \"A.esm\", \"sources\": [\"Original/MyMod.esm\"] } ]", "not a .ba2 archive")]
    [InlineData("\"reuse\": [ { \"from\": \"A.esm\", \"sources\": [\"dist\"] } ]", "is, holds or is inside dist")]
    [InlineData("\"reuse\": [ { \"from\": \"A.esm\", \"sources\": [\".build\"] } ]", "is, holds or is inside")]
    [InlineData("\"reuse\": [ { \"from\": \"A.esm\", \"extra\": 1 } ]", "extra")]
    [InlineData("\"reuse\": { \"from\": \"A.esm\" }", "not a list")]
    [InlineData("\"replace\": [ \"MyMod.esm\" ]", "is this mod's own plugin")]
    [InlineData("\"replace\": [ \"A.esm\", \"A.esm\" ]", "in the replace list twice")]
    [InlineData("\"replace\": [ \"A.txt\" ]", "isn't a plugin file name")]
    public void BadReuseAndReplaceEntriesAreProblems(string field, string expected)
    {
        using var t = new TempDir();
        t.File(Path.Combine("Original", "MyMod.esm"));
        t.File(Path.Combine("dist", "MyMod.esm"));
        t.Dir(Path.Combine(".build", "voice"));
        t.File(Path.Combine("Voice", "npcfa", "00000001.wav"));
        var problems = new List<ProjectProblem>();
        Assert.Null(SfModProject.Load(t.File("sfmod.json", Json.Replace("\"source\": \"Voice\"", "\"source\": \"Voice\", " + field)), problems));
        Assert.Contains(problems, x => !x.IsWarning && (x.Problem + x.Field).Contains(expected));
    }

    [Fact]
    public void ReplaceWithNoWavFolderIsAProblemButReuseAloneIsFine()
    {
        using var t = new TempDir();
        t.File(Path.Combine("Original", "MyMod.esm"));
        var problems = new List<ProjectProblem>();
        Assert.Null(SfModProject.Load(t.File("sfmod.json", Json.Replace("\"source\": \"Voice\"", "\"reuse\": [ { \"from\": \"A.esm\" } ], \"replace\": [ \"A.esm\" ]")), problems));
        Assert.Contains(problems, x => x.Field == "voice.replace" && x.Problem.Contains("voice.source isn't given"));
        problems.Clear();
        Assert.Null(SfModProject.Load(t.File("sfmod.json", Json.Replace("\"source\": \"Voice\"", "\"source\": null, \"reuse\": [ { \"from\": \"A.esm\" } ], \"replace\": [ \"A.esm\" ]")), problems));
        Assert.Contains(problems, x => x.Field == "voice.replace" && x.Problem.Contains("voice.source isn't given"));
        problems.Clear();
        var p = SfModProject.Load(t.File("sfmod.json", Json.Replace("\"source\": \"Voice\"", "\"reuse\": [ { \"from\": \"Starfield.esm\" } ]")), problems);
        Assert.NotNull(p);
        Assert.Null(p!.Voice!.Source);
        Assert.Equal("Starfield.esm", p.Voice.Reuse.Single().From);
    }

    // ---- console voice ("xbox": true, 0.8.0) ----

    const string XboxJson = """
        {
          "plugin": "MyMod.esm",
          "version": "0.1.0",
          "builder": { "prebuilt": "Original/MyMod.esm" },
          "xbox": true,
          "assets": { "source": "Assets" },
          "voice": { "source": "Voice", "reuse": [ { "from": "HelperCrew.esm" } ] }
        }
        """;

    /// <summary>The console rig: two lines with WAVs, one reused from a master's archive, one shipped as a .wem in
    /// assets.source, and vgmstream on PATH.</summary>
    static Rig ConsoleRig(out string masters)
    {
        var r = new Rig(XboxJson);
        r.Tsv += Row("npcfmyvoice", "0001A2B5", "An old line, said again.") + Row("npcfmyvoice", "0001A2B6", "A shipped line.");
        masters = r.T.Dir("masters");
        r.Archive(Path.Combine("masters", "HelperCrew - Main.ba2"),
            Voiced("HelperCrew.esm", "npcfmyvoice", "0001A2B5", ".wem", "her recording"), Voiced("HelperCrew.esm", "npcfmyvoice", "0001A2B5", ".ffxanim", "her lips"));
        r.T.File(Path.Combine("mod", "Assets", "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "0001A2B6.wem"), "an old recording");
        r.T.File(Path.Combine("bin", Fake.ExeName("vgmstream-cli")), "made-up vgmstream");
        return r;
    }

    static string Text(string path) => System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(path));

    [Fact]
    public void XboxMakesAnOpusCopyOfEveryVoiceFileForBothConsolesInOneWwiseRun()
    {
        using var r = ConsoleRig(out var masters);
        Assert.Equal(0, r.Run(out var o, "--masters-dir", masters));
        Assert.Contains("RESULT: OK", o);
        // the PC run as before, then one run for both consoles
        Assert.Equal(new[] { "Windows", "XboxCreation PS5Creation" }, r.Platforms);
        var console = r.WwiseSources[1];
        Assert.Equal(4, Regex.Matches(console, "<Source ").Count);
        Assert.Contains(@"Destination=""Sound\Voice\MyMod.esm\npcfmyvoice\0001A2B3.wem""", console);
        // the lines with a WAV are made from the WAV; the reused and the shipped .wem are decoded first
        Assert.EndsWith("XboxCreation wem of wav one", Text(r.Console("data-xbox", "MyMod.esm", "npcfmyvoice", "0001A2B3.wem")));
        Assert.EndsWith("PS5Creation wem of wav two", Text(r.Console("data-ps", "MyMod.esm", "npcfmyvoice", "0001A2B4.wem")));
        Assert.EndsWith("PS5Creation wem of wav of her recording", Text(r.Console("data-ps", "MyMod.esm", "npcfmyvoice", "0001A2B5.wem")));
        Assert.EndsWith("XboxCreation wem of wav of an old recording", Text(r.Console("data-xbox", "MyMod.esm", "npcfmyvoice", "0001A2B6.wem")));
        Assert.Equal(2, r.Decoded.Count);
        Assert.Contains("console  4 voice file(s) for Xbox and PlayStation: 4 to make, 0 unchanged", o);
        // only .wem files: the lip files come from data for every platform
        Assert.Empty(Directory.GetFiles(r.Mod(".build", "voice", "data-xbox"), "*.ffxanim", SearchOption.AllDirectories));
        Assert.Equal(4, Directory.GetFiles(r.Mod(".build", "voice", "data-ps"), "*", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public void AConsoleRerunWithNothingChangedRunsNeitherWwiseNorVgmstream()
    {
        using var r = ConsoleRig(out var masters);
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        r.Env.Execs.Clear();
        Assert.Equal(0, r.Run(out var o, "--masters-dir", masters));
        Assert.Contains("4 voice file(s) for Xbox and PlayStation: 0 to make, 4 unchanged", o);
        Assert.Equal(0, r.Ran("WwiseConsole") + r.Ran("vgmstream-cli"));
        // a changed WAV makes only its own console copy again
        r.Wav("npcfmyvoice", "0001A2B3", "wav one, new take");
        Assert.Equal(0, r.Run(out o, "--masters-dir", masters));
        Assert.Single(Regex.Matches(r.WwiseSources[^1], "<Source "));
        Assert.Equal(0, r.Ran("vgmstream-cli"));
        Assert.EndsWith("XboxCreation wem of wav one, new take", Text(r.Console("data-xbox", "MyMod.esm", "npcfmyvoice", "0001A2B3.wem")));
    }

    [Fact]
    public void AConsoleWemThatIsntOpusFails()
    {
        using var r = ConsoleRig(out var masters);
        r.ConsoleTag = 0xFFFF;
        Assert.Equal(ExitCodes.Failed, r.Run(out var o, "--masters-dir", masters));
        Assert.Contains("RESULT: FAILED", o);
        Assert.Contains("0x3041", o);
        Assert.Contains("0001A2B3", o);
        Assert.False(File.Exists(r.Console("data-xbox", "MyMod.esm", "npcfmyvoice", "0001A2B3.wem")));
    }

    [Fact]
    public void NoVgmstreamIsCannotMakeVoiceOnlyWhenAFileHasNoWav()
    {
        using var r = ConsoleRig(out var masters);
        File.Delete(Path.Combine(r.T.Path, "bin", Fake.ExeName("vgmstream-cli")));
        Assert.Equal(ExitCodes.BadInput, r.Run(out var o, "--masters-dir", masters));
        Assert.Contains("RESULT: CANNOT MAKE VOICE (vgmstream", o);
        Assert.Contains("--vgmstream", o);
        // with WAVs for every line, no decoder is needed
        using var w = new Rig(Json.Replace("\"voice\"", "\"xbox\": true, \"voice\""));
        Assert.Equal(0, w.Run(out o));
        Assert.Equal(2, Directory.GetFiles(w.Mod(".build", "voice", "data-xbox"), "*.wem", SearchOption.AllDirectories).Length);
    }

    // 0.9.0 (next step 3): with "xbox" the Wwise version WARNING printed once per Wwise run (PC and console)
    [Fact]
    public void TheWwiseVersionWarningPrintsOnce()
    {
        using var r = ConsoleRig(out var masters);
        var other = Path.Combine(r.T.Path, "Wwise2023.1.0.8367");
        r.T.File(Path.Combine("Wwise2023.1.0.8367", "Authoring", "x64", "Release", "bin", "WwiseConsole.exe"), "made-up wwise");
        Assert.Equal(0, r.Run(out var o, "--masters-dir", masters, "--wwise", other));
        Assert.Equal(new[] { "Windows", "XboxCreation PS5Creation" }, r.Platforms);
        Assert.Single(Regex.Matches(o, "is Wwise 2023\\.1"));
    }

    // 0.9.0 (next step 3): a failed console step (vgmstream missing) left cache.json without the console entries, so
    // the next run made every console copy again
    [Fact]
    public void AFailedConsoleStepKeepsTheConsoleCacheOfTheFilesItDidntTouch()
    {
        using var r = ConsoleRig(out var masters);
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        var vgmstream = Path.Combine(r.T.Path, "bin", Fake.ExeName("vgmstream-cli"));
        File.Delete(vgmstream);
        r.Wav("npcfmyvoice", "0001A2B3", "wav one, new take");
        r.T.File(Path.Combine("mod", "Assets", "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "0001A2B6.wem"), "a new recording");
        Assert.Equal(ExitCodes.BadInput, r.Run(out var o, "--masters-dir", masters));
        Assert.Contains("RESULT: CANNOT MAKE VOICE (vgmstream", o);
        r.T.File(Path.Combine("bin", Fake.ExeName("vgmstream-cli")), "made-up vgmstream");
        Assert.Equal(0, r.Run(out o, "--masters-dir", masters));
        Assert.Contains("console  4 voice file(s) for Xbox and PlayStation: 2 to make, 2 unchanged", o);
        Assert.EndsWith("XboxCreation wem of wav one, new take", Text(r.Console("data-xbox", "MyMod.esm", "npcfmyvoice", "0001A2B3.wem")));
        Assert.EndsWith("XboxCreation wem of wav of a new recording", Text(r.Console("data-xbox", "MyMod.esm", "npcfmyvoice", "0001A2B6.wem")));
    }

    // 0.12.0: a run that failed while it put the console copies in place left the old cache entries, so with the old WAV
    // back the next run kept the rejected recording for that console
    [Fact]
    public void AWavPutBackAfterAFailedConsoleCopyIsMadeAgain()
    {
        using var r = ConsoleRig(out var masters);
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        var xbox = r.Console("data-xbox", "MyMod.esm", "npcfmyvoice", "0001A2B3.wem");
        var ps = r.Console("data-ps", "MyMod.esm", "npcfmyvoice", "0001A2B3.wem");
        var old = File.ReadAllBytes(ps);
        r.Wav("npcfmyvoice", "0001A2B3", "a bad take");
        File.Delete(ps);
        Directory.CreateDirectory(ps);   // the PlayStation copy can't be written
        Assert.NotEqual(0, r.Run(out _, "--masters-dir", masters));
        Assert.EndsWith("wem of a bad take", Text(xbox));
        Directory.Delete(ps);
        File.WriteAllBytes(ps, old);
        r.Wav("npcfmyvoice", "0001A2B3", "wav one");
        Assert.Equal(0, r.Run(out var o, "--masters-dir", masters));
        Assert.EndsWith("XboxCreation wem of wav one", Text(xbox));
        Assert.Contains("console  4 voice file(s) for Xbox and PlayStation: 1 to make, 3 unchanged", o);
    }

    [Fact]
    public void VgmstreamCanBeGivenAsAFolderOrTheExe()
    {
        using var r = ConsoleRig(out var masters);
        var exe = Path.Combine(r.T.Path, "bin", Fake.ExeName("vgmstream-cli"));
        var moved = r.T.File(Path.Combine("tools", "vgmstream", Path.GetFileName(exe)), "made-up vgmstream");
        File.Delete(exe);
        Assert.Equal(0, r.Run(out var o, "--masters-dir", masters, "--vgmstream", Path.GetDirectoryName(moved)!));
        Assert.Equal(2, r.Decoded.Count);
        // a wrong one matters only when a file needs decoding (like --wwise, it is looked for only then)
        Assert.Equal(0, r.Run(out o, "--masters-dir", masters, "--vgmstream", Path.Combine(r.T.Path, "no such folder")));
        r.T.File(Path.Combine("mod", "Assets", "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "0001A2B6.wem"), "a new recording");
        Assert.Equal(ExitCodes.BadInput, r.Run(out o, "--masters-dir", masters, "--vgmstream", Path.Combine(r.T.Path, "no such folder")));
        Assert.Contains("RESULT: CANNOT MAKE VOICE (--vgmstream", o);
    }

    [Fact]
    public void OldConsoleFilesAreDeletedAndXboxOffMakesNone()
    {
        using var r = ConsoleRig(out var masters);
        var stale = r.T.File(Path.Combine("mod", ".build", "voice", "data-xbox", "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "00000001.wem"), "left from an old build");
        Assert.Equal(0, r.Run(out var o, "--masters-dir", masters));
        Assert.False(File.Exists(stale));
        Assert.True(File.Exists(r.Console("data-xbox", "MyMod.esm", "npcfmyvoice", "0001A2B3.wem")));
        // with "xbox" off, the console folders go, so a stale set never ships
        File.WriteAllText(r.Sfmod, XboxJson.Replace("\"xbox\": true", "\"xbox\": false"));
        r.Platforms.Clear();
        Assert.Equal(0, r.Run(out o, "--masters-dir", masters));
        Assert.False(Directory.Exists(r.Mod(".build", "voice", "data-xbox")));
        Assert.False(Directory.Exists(r.Mod(".build", "voice", "data-ps")));
        Assert.DoesNotContain(r.Platforms, x => x.Contains("XboxCreation"));
    }

    [Fact]
    public void WithXboxAVoiceSectionMayOnlyMakeConsoleCopiesOfTheAssetsVoice()
    {
        var json = XboxJson.Replace("\"source\": \"Voice\", \"reuse\": [ { \"from\": \"HelperCrew.esm\" } ] ", "");
        using var r = new Rig(json);
        r.Tsv = Header + Row("npcfmyvoice", "0001A2B6", "A shipped line.");
        r.T.File(Path.Combine("mod", "Assets", "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "0001A2B6.wem"), "an old recording");
        r.T.File(Path.Combine("bin", Fake.ExeName("vgmstream-cli")), "made-up vgmstream");
        Assert.Equal(0, r.Run(out var o));
        Assert.Equal(new[] { "XboxCreation PS5Creation" }, r.Platforms);
        Assert.EndsWith("PS5Creation wem of wav of an old recording", Text(r.Console("data-ps", "MyMod.esm", "npcfmyvoice", "0001A2B6.wem")));
        // without a voice .wem in the assets, such a section still needs a source or a reuse list
        using var t = new TempDir();
        t.File(Path.Combine("Original", "MyMod.esm"));
        t.File(Path.Combine("Assets", "Meshes", "a.nif"));
        var problems = new List<ProjectProblem>();
        Assert.Null(SfModProject.Load(t.File("sfmod.json", json), problems));
        Assert.Contains(problems, x => x.Field == "voice.source" && x.Problem.Contains("missing"));
    }

    // 0.8.0 code review round 1: the console step empties voice.out\work\console without emptying work first (no PC
    // line to make), so a link or junction on work itself would lead that delete out of the mod's folder
    [Fact]
    public void AConsoleRunRefusesALinkOnVoiceOutWorkAndDeletesNothingOutside()
    {
        var json = XboxJson.Replace("\"source\": \"Voice\", \"reuse\": [ { \"from\": \"HelperCrew.esm\" } ] ", "");
        using var r = new Rig(json);
        r.Tsv = Header + Row("npcfmyvoice", "0001A2B6", "A shipped line.");
        r.T.File(Path.Combine("mod", "Assets", "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "0001A2B6.wem"), "an old recording");
        r.T.File(Path.Combine("bin", Fake.ExeName("vgmstream-cli")), "made-up vgmstream");
        var outside = Path.Combine(r.T.Path, "outside");
        var victim = r.T.File(Path.Combine("outside", "console", "keep.txt"), "not the mod's file");
        var work = r.Mod(".build", "voice", "work");
        Directory.CreateDirectory(Path.GetDirectoryName(work)!);
        Link(work, outside);
        Assert.Equal(ExitCodes.BadInput, r.Run(out var o));
        Assert.Contains("RESULT: CANNOT MAKE VOICE (", o);
        Assert.True(o.Contains("link or junction"), o);
        Assert.True(File.Exists(victim));
        Assert.Empty(r.Platforms);
    }

    static int Pack(Rig r, out string output)
    {
        var sw = new StringWriter();
        var code = App.Run(new[] { "pack", r.Sfmod, "--game", r.Game }, r.Env, sw);
        output = sw.ToString();
        return code;
    }

    // 0.12.0: after two failed runs, the PC .wem had its old bytes again, and the record pack trusts still named them for a
    // console copy of the rejected recording
    [Fact]
    public void PackRefusesTheConsoleCopyOfARejectedRecording()
    {
        using var r = ConsoleRig(out var masters);
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        var ps = r.Console("data-ps", "MyMod.esm", "npcfmyvoice", "0001A2B3.wem");
        var old = File.ReadAllBytes(ps);
        r.Wav("npcfmyvoice", "0001A2B3", "a bad take");
        File.Delete(ps);
        Directory.CreateDirectory(ps);   // the PlayStation copy can't be written
        Assert.NotEqual(0, r.Run(out _, "--masters-dir", masters));
        Directory.Delete(ps);
        File.WriteAllBytes(ps, old);
        // the old WAV is back, and the console step fails before it makes the copies again
        r.Wav("npcfmyvoice", "0001A2B3", "wav one");
        File.Delete(Path.Combine(r.T.Path, "bin", Fake.ExeName("vgmstream-cli")));
        r.T.File(Path.Combine("mod", "Assets", "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "0001A2B6.wem"), "a new recording");
        Assert.NotEqual(0, r.Run(out _, "--masters-dir", masters));
        r.T.File(Path.Combine("mod", "Assets", "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "0001A2B6.wem"), "an old recording");
        Assert.EndsWith("XboxCreation wem of a bad take", Text(r.Console("data-xbox", "MyMod.esm", "npcfmyvoice", "0001A2B3.wem")));
        File.Delete(Mark(r));   // as a version before 0.12.1 left it: the older check still holds
        Assert.Equal(ExitCodes.BadInput, Pack(r, out var o));
        Assert.Contains("0001A2B3.wem", o);
        Assert.Contains("doesn't name it", o);
    }

    /// <summary>The mark a voice run leaves in voice.out until it ends OK.</summary>
    static string Mark(Rig r) => r.Mod(".build", "voice", "voice-unfinished.txt");

    static void RefusedByTheMark(Rig r)
    {
        r.Env.Execs.Clear();
        Assert.Equal(ExitCodes.BadInput, Pack(r, out var o));
        Assert.Contains("RESULT: CANNOT PACK (the last voice run didn't end OK", o);
        Assert.Contains("Fix: run sf-mod-build voice", o);
        Assert.Equal(0, r.Ran("Archive2"));
    }

    // 0.12.1: a voice run that failed after Wwise's new .wem was in place left it in voice.out, and pack run by itself
    // packed the rejected recording and ended OK
    [Fact]
    public void PackRefusesTheFilesOfAFailedVoiceRunUntilVoiceEndsOk()
    {
        using var r = new Rig();
        Assert.Equal(0, r.Run(out _));
        Assert.Equal(0, Pack(r, out _));
        Assert.False(File.Exists(Mark(r)));
        r.Wav("npcfmyvoice", "0001A2B3", "a bad take");
        FailsAtTheLipsOf(r, "0001A2B3");
        Assert.Equal("wem of a bad take", File.ReadAllText(r.Data("npcfmyvoice", "0001A2B3.wem")));
        RefusedByTheMark(r);
        // nothing was deleted: the archive of the last good pack is still in dist
        Assert.True(File.Exists(r.Mod("dist", "MyMod - Main.ba2")));
        // the good WAV is back, but voice hasn't run again
        r.Wav("npcfmyvoice", "0001A2B3", "wav one");
        RefusedByTheMark(r);
        // a run that stops early (no Wwise) doesn't clear it
        var wwise = r.Env.Vars["WWISEROOT"];
        r.Env.Vars.Remove("WWISEROOT");
        Assert.Equal(ExitCodes.BadInput, r.Run(out _));
        RefusedByTheMark(r);
        r.Env.Vars["WWISEROOT"] = wwise;
        Assert.Equal(0, r.Run(out _));
        Assert.False(File.Exists(Mark(r)));
        Assert.Equal(0, Pack(r, out _));
        Assert.Equal("wem of wav one", r.Packed["MyMod - Main.ba2"].Files[@"Sound\Voice\MyMod.esm\npcfmyvoice\0001A2B3.wem"]);
    }

    // a killed run prints nothing and cleans nothing up, so the mark must be there before anything changes
    [Fact]
    public void TheMarkIsThereWhileVoiceChangesFilesSoAKilledRunLeavesIt()
    {
        using var r = ConsoleRig(out var masters);
        var real = r.Env.ExecResult!;
        var seen = new List<string>();
        var unmarked = new List<string>();
        r.Env.ExecResult = (exe, args, dir) =>
        {
            var name = Path.GetFileNameWithoutExtension(exe);
            // voice.out changes from the list of lines on, which the first program makes
            seen.Add(name);
            if (!File.Exists(Mark(r))) unmarked.Add($"{name} {args}");
            return real(exe, args, dir);
        };
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        Assert.Empty(unmarked);
        Assert.Equal(new[] { "LipGenerator", "WwiseConsole", "ffxc", "sf-mod-check", "vgmstream-cli" }, seen.Distinct().Order(StringComparer.Ordinal));
        Assert.False(File.Exists(Mark(r)));
        Assert.Equal(0, Pack(r, out _));
    }

    [Fact]
    public void PackRefusesTheFilesOfAFailedConsoleStep()
    {
        using var r = ConsoleRig(out var masters);
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        Assert.Equal(0, Pack(r, out _));
        r.Wav("npcfmyvoice", "0001A2B3", "a bad take");
        r.ConsoleTag = 0xFFFF;
        Assert.Equal(ExitCodes.Failed, r.Run(out _, "--masters-dir", masters));
        RefusedByTheMark(r);
        r.ConsoleTag = Voice.OpusTag;
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        Assert.Equal(0, Pack(r, out _));
    }

    [Fact]
    public void PackRefusesTheFilesOfAVoiceRunThatFailedWhileItReused()
    {
        using var r = new Rig(ReuseJson);
        r.Tsv += Row("npcfmyvoice", "0001A2B5", "An old line, said again.") + Row("npcfmyvoice", "0001A2B6", "Another old line.");
        var masters = r.T.Dir("masters");
        var first = Voiced("HelperCrew.esm", "npcfmyvoice", "0001A2B5", ".wem", "her recording");
        var second = Voiced("HelperCrew.esm", "npcfmyvoice", "0001A2B6", ".wem", "her second recording");
        var archive = r.Archive(Path.Combine("masters", "HelperCrew - Main.ba2"), first, second);
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        r.Archives[archive][first.Item1] = "another recording";
        var real = r.Env.ExecResult!;
        r.Env.ExecResult = (exe, args, dir) => args.StartsWith("ba2 extract", StringComparison.Ordinal) && args.Contains(second.Item1) ? new ProcessResult(2, "RESULT: CANNOT READ") : real(exe, args, dir);
        Assert.Equal(ExitCodes.BadInput, r.Run(out _, "--masters-dir", masters));
        Assert.Equal("another recording", File.ReadAllText(r.Data("npcfmyvoice", "0001A2B5.wem")));
        RefusedByTheMark(r);
        r.Env.ExecResult = real;
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        Assert.Equal(0, Pack(r, out _));
    }

    // the author asked for a line and voice said FAILED, so pack may not leave it out and say OK, also when no file changed
    [Theory]
    [InlineData("0001A2B3")]   // a new take of a line that is there
    [InlineData("0001A2B4")]   // a new line
    public void AVoiceRunWhereWwiseMakesNothingStopsPack(string file)
    {
        using var r = new Rig();
        if (file == "0001A2B4") r.Tsv += Row("npcfmyvoice", file, "Goodbye for now.");
        Assert.Equal(0, r.Run(out _));
        Assert.Equal(0, Pack(r, out _));
        r.Wav("npcfmyvoice", file, "a take Wwise can't read");
        var real = r.Env.ExecResult!;
        r.Env.ExecResult = (exe, args, dir) => Path.GetFileNameWithoutExtension(exe) == "WwiseConsole" ? new ProcessResult(2, "error: not a WAV") : real(exe, args, dir);
        Assert.Equal(ExitCodes.Failed, r.Run(out var o));
        Assert.Contains("Wwise made no .wem for 1 line(s)", o);
        r.Env.ExecResult = real;
        RefusedByTheMark(r);
        Assert.Equal(0, r.Run(out _));
        Assert.Equal(0, Pack(r, out _));
        Assert.Equal("wem of a take Wwise can't read", r.Packed["MyMod - Main.ba2"].Files[$@"Sound\Voice\MyMod.esm\npcfmyvoice\{file}.wem"]);
    }

    // 0.12.1, bug hunt: with nothing else to pack, a first voice run that made nothing left no file that says the mod has a
    // Main archive, so zip and kit run by themselves ended OK with the plugin alone
    [Fact]
    public void ZipRefusesWhenAFirstVoiceRunMadeNothingAndThereIsNoArchive()
    {
        using var r = new Rig();
        int ZipIt(out string output)
        {
            var sw = new StringWriter();
            var code = App.Run(new[] { "zip", r.Sfmod }, r.Env, sw);
            output = sw.ToString();
            return code;
        }
        var real = r.Env.ExecResult!;
        r.Env.ExecResult = (exe, args, dir) => Path.GetFileNameWithoutExtension(exe) == "WwiseConsole" ? new ProcessResult(2, "error: not a WAV") : real(exe, args, dir);
        Assert.Equal(ExitCodes.Failed, r.Run(out _));
        r.Env.ExecResult = real;
        RefusedByTheMark(r);
        Assert.Equal(ExitCodes.BadInput, ZipIt(out var o));
        Assert.Contains("RESULT: CANNOT ZIP (there is no \"MyMod - Main.ba2\"", o);
        Assert.Contains("the last voice run didn't end OK. Fix: run sf-mod-build voice until it ends OK", o);
        Assert.Empty(Directory.GetFiles(r.Mod(), "*.zip"));
        Assert.Equal(0, r.Run(out _));
        Assert.Equal(0, Pack(r, out _));
        // a later failed run leaves the last good archive, which zip takes on purpose (README)
        r.Wav("npcfmyvoice", "0001A2B3", "a take Wwise can't read");
        r.Env.ExecResult = (exe, args, dir) => Path.GetFileNameWithoutExtension(exe) == "WwiseConsole" ? new ProcessResult(2, "error: not a WAV") : real(exe, args, dir);
        Assert.Equal(ExitCodes.Failed, r.Run(out _));
        Assert.Equal(0, ZipIt(out _));
    }

    // voice had a line to make and couldn't empty its own folder: it left no mark, and pack and zip took the old take
    [Theory]
    [InlineData("work")]
    [InlineData("wwise")]   // the copy of the Creation Kit's Wwise project, made again when that project changes
    public void VoiceWritesItsMarkBeforeItEmptiesItsOwnFolders(string folder)
    {
        using var r = new Rig();
        Assert.Equal(0, r.Run(out _));
        Assert.Equal(0, Pack(r, out _));
        r.Wav("npcfmyvoice", "0001A2B3", "a new take");
        var held = r.Mod(".build", "voice", "work", "convert.wsources");
        if (folder == "wwise")
        {
            held = r.Mod(".build", "voice", "wwise", "Starfield", "Starfield.wproj");
            r.T.File(Path.Combine("game", "Tools", "wwise", "Starfield", "Starfield.wproj"), "a newer made-up project");
        }
        using (new Held(held))
        {
            Assert.Equal(ExitCodes.BadInput, r.Run(out var o));
            Assert.Contains(folder == "work" ? "work can't be emptied" : "Wwise project couldn't be copied", o);
            Assert.Single(o.Split('\n'), x => x.StartsWith("RESULT:", StringComparison.Ordinal));
        }
        RefusedByTheMark(r);
        Assert.Equal(0, r.Run(out _));
        Assert.Equal(0, Pack(r, out _));
        Assert.Equal("wem of a new take", r.Packed["MyMod - Main.ba2"].Files[@"Sound\Voice\MyMod.esm\npcfmyvoice\0001A2B3.wem"]);
    }

    // another program (an audio editor, a spreadsheet) has a file open that voice needs before it knows which lines to make:
    // it left no mark, and pack and zip took the old take
    [Theory]
    [InlineData("wav")]
    [InlineData("list")]
    public void AVoiceRunThatCantReadAWavOrReplaceItsListStopsPack(string held)
    {
        // a list that is only open can be deleted on Linux, so voice doesn't stop there
        if (held == "list" && !OperatingSystem.IsWindows()) return;
        using var r = new Rig();
        Assert.Equal(0, r.Run(out _));
        Assert.Equal(0, Pack(r, out _));
        r.Wav("npcfmyvoice", "0001A2B3", "a new take");
        var file = held == "wav" ? r.Mod("Voice", "npcfmyvoice", "0001A2B3.wav") : r.Mod(".build", "voice", "lines.tsv");
        FileStream? open = null;
        if (OperatingSystem.IsWindows()) open = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
        else File.SetUnixFileMode(file, UnixFileMode.None);
        try
        {
            Assert.Equal(ExitCodes.BadInput, r.Run(out var o));
            Assert.Contains($"RESULT: CANNOT MAKE VOICE ({file} can't be {(held == "wav" ? "read" : "replaced")}", o);
            Assert.Single(o.Split('\n'), x => x.StartsWith("RESULT:", StringComparison.Ordinal));
        }
        finally
        {
            open?.Dispose();
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        RefusedByTheMark(r);
        Assert.Equal(0, r.Run(out _));
        Assert.Equal(0, Pack(r, out _));
        Assert.Equal("wem of a new take", r.Packed["MyMod - Main.ba2"].Files[@"Sound\Voice\MyMod.esm\npcfmyvoice\0001A2B3.wem"]);
    }

    // the same when sf-mod-check can't list the lines: a new take may be waiting
    [Theory]
    [InlineData("exit code", "sf-mod-check voice-lines didn't write the list (exit code 2")]
    [InlineData("not run", "couldn't be run: it was stopped")]
    [InlineData("bad list", "its header lacks the column(s) FILENAME")]
    [InlineData("a master's list", "sf-mod-check voice-lines didn't write the list (exit code 2")]
    public void AVoiceRunThatCantListTheLinesStopsPack(string how, string says)
    {
        using var r = new Rig(how == "a master's list" ? ReplaceJson : Json);
        r.Masters("HelperCrew.esm");
        var masters = r.T.Dir("masters");
        r.T.File(Path.Combine("masters", "HelperCrew.esm"), "made-up master");
        r.T.File(Path.Combine("mod", "Voice", "Sound", "Voice", "HelperCrew.esm", "npcfmyvoice", "0001A2B3.wav"), "a take of hers");
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        Assert.Equal(0, Pack(r, out _));
        r.Wav("npcfmyvoice", "0001A2B3", "a new take");
        var good = r.Env.ExecResult!;
        r.Env.ExecResult = (exe, args, dir) =>
        {
            if (Path.GetFileNameWithoutExtension(exe) != "sf-mod-check" || !args.StartsWith("voice-lines", StringComparison.Ordinal)) return good(exe, args, dir);
            if (how == "a master's list" && args.Contains("MyMod.esm\"", StringComparison.Ordinal)) return good(exe, args, dir);
            if (how == "not run") return new ProcessResult(-1, "", "it was stopped");
            if (how != "bad list") return new ProcessResult(2, "RESULT: CANNOT CHECK (made up)");
            r.Tsv = "VOICE TYPE\tRESPONSE TEXT\tSEX\n";
            return good(exe, args, dir);
        };
        var tsv = r.Tsv;
        Assert.Equal(ExitCodes.BadInput, r.Run(out var o, "--masters-dir", masters));
        Assert.Contains("RESULT: CANNOT MAKE VOICE (", o);
        Assert.Contains(says, o);
        Assert.Single(o.Split('\n'), x => x.StartsWith("RESULT: CANNOT MAKE", StringComparison.Ordinal));
        RefusedByTheMark(r);
        r.Env.ExecResult = good;
        r.Tsv = tsv;
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        Assert.Equal(0, Pack(r, out _));
        Assert.Equal("wem of a new take", r.Packed["MyMod - Main.ba2"].Files[@"Sound\Voice\MyMod.esm\npcfmyvoice\0001A2B3.wem"]);
    }

    /// <summary>While the result lives, the file can be read but not written.</summary>
    static IDisposable NotWritable(string file)
    {
        if (OperatingSystem.IsWindows()) return new Held(file);
        File.SetUnixFileMode(file, UnixFileMode.UserRead);
        return new Undo(() => File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite));
    }

    sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    // the mark is there from before voice first changes anything, so every exit that isn't OK leaves it, whatever stopped the
    // run (the tests around this one have the other exits)
    [Theory]
    [InlineData("the list can't be read", "lines.tsv can't be read")]
    [InlineData("the plugin's masters can't be read", "the masters of")]
    [InlineData("not a master", "but it isn't a master of MyMod.esm")]
    [InlineData("the master isn't found", "HelperCrew.esm is in voice.replace, but it isn't in a --masters-dir folder")]
    [InlineData("two sound files", "1 line(s) would have two sound files")]
    [InlineData("the cache is held", "cache.json can't be written")]
    [InlineData("an old file is held", "can't be tidied")]
    [InlineData("an old console folder is held", "holds console copies from an earlier build and can't be deleted")]
    public void EveryExitOfVoiceAfterItsFirstChangeStopsPack(string how, string says)
    {
        using var r = new Rig(ReplaceJson.Replace("\"voice\":", "\"assets\": { \"source\": \"Assets\" }, \"voice\":"));
        r.Masters("HelperCrew.esm");
        var masters = r.T.Dir("masters");
        var master = r.T.File(Path.Combine("masters", "HelperCrew.esm"), "made-up master");
        r.T.File(Path.Combine("mod", "Voice", "Sound", "Voice", "HelperCrew.esm", "npcfmyvoice", "0001A2B3.wav"), "a take of hers");
        r.T.File(Path.Combine("mod", "Assets", "meshes", "stone.nif"), "made-up mesh");
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        Assert.Equal(0, Pack(r, out _));

        r.Wav("npcfmyvoice", "0001A2B3", "a new take");
        var good = r.Env.ExecResult!;
        IDisposable undo;
        switch (how)
        {
            case "the list can't be read":
                var tsv = r.Mod(".build", "voice", "lines.tsv");
                FileStream? open = null;
                r.Env.ExecResult = (exe, args, dir) =>
                {
                    var result = good(exe, args, dir);
                    if (!args.StartsWith("voice-lines", StringComparison.Ordinal)) return result;
                    if (OperatingSystem.IsWindows()) open = new FileStream(tsv, FileMode.Open, FileAccess.Read, FileShare.None);
                    else File.SetUnixFileMode(tsv, UnixFileMode.None);
                    return result;
                };
                undo = new Undo(() => { open?.Dispose(); r.Env.ExecResult = good; });
                break;
            case "the plugin's masters can't be read":
                File.WriteAllText(r.Mod("dist", "MyMod.esm"), "not a plugin");
                undo = new Undo(() => r.Masters("HelperCrew.esm"));
                break;
            case "not a master":
                r.Masters("Starfield.esm");
                undo = new Undo(() => r.Masters("HelperCrew.esm"));
                break;
            case "the master isn't found":
                File.Delete(master);
                undo = new Undo(() => File.WriteAllText(master, "made-up master"));
                break;
            case "two sound files":
                var twice = r.T.File(Path.Combine("mod", "Assets", "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "0001A2B3.wem"), "a second sound file");
                undo = new Undo(() => File.Delete(twice));
                break;
            case "the cache is held":
                undo = NotWritable(r.Mod(".build", "voice", "cache.json"));
                break;
            case "an old file is held":
                File.Delete(r.Mod("Voice", "npcfmyvoice", "0001A2B4.wav"));
                undo = new Held(r.Data("npcfmyvoice", "0001A2B4.wem"));
                break;
            default:
                undo = new Held(r.T.File(Path.Combine("mod", ".build", "voice", "data-xbox", "old", "old.wem"), "an old console copy"));
                break;
        }
        using (undo)
        {
            Assert.True(r.Run(out var o, "--masters-dir", masters) == ExitCodes.BadInput, o);
            Assert.Contains("RESULT: CANNOT MAKE VOICE (", o);
            Assert.Contains(says, o);
            Assert.Single(o.Split('\n'), x => x.StartsWith("RESULT: CANNOT MAKE", StringComparison.Ordinal));
        }
        RefusedByTheMark(r);
        Assert.True(r.Run(out var again, "--masters-dir", masters) == 0, again);
        Assert.Equal(0, Pack(r, out _));
        Assert.Equal("wem of a new take", r.Packed["MyMod - Main.ba2"].Files[@"Sound\Voice\MyMod.esm\npcfmyvoice\0001A2B3.wem"]);
    }

    // a made file that another program (a player) has open ended with a general CANNOT RUN line and no fix
    [Theory]
    [InlineData("0001A2B3.wem")]
    [InlineData("0001A2B3.ffxanim")]
    [InlineData("console")]
    public void AMadeFileThatIsHeldIsNamedWithTheFix(string name)
    {
        using var r = ConsoleRig(out var masters);
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        r.Wav("npcfmyvoice", "0001A2B3", "a new take");
        var file = name == "console" ? r.Console("data-xbox", "MyMod.esm", "npcfmyvoice", "0001A2B3.wem") : r.Data("npcfmyvoice", name);
        using (NotWritable(file))
        {
            Assert.Equal(ExitCodes.BadInput, r.Run(out var o, "--masters-dir", masters));
            var result = Assert.Single(o.Split('\n'), x => x.StartsWith("RESULT:", StringComparison.Ordinal));
            Assert.StartsWith($"RESULT: CANNOT MAKE VOICE ({file} can't be written: ", result);
            Assert.Contains("close any program using files there", result);
        }
        RefusedByTheMark(r);
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        Assert.Equal(0, Pack(r, out _));
        Assert.Equal("wem of a new take", r.Packed["MyMod - Main.ba2"].Files[@"Sound\Voice\MyMod.esm\npcfmyvoice\0001A2B3.wem"]);
    }

    [Fact]
    public void AVoiceRunThatIsRefusedOrHasNothingToDoDoesntStopPack()
    {
        using var r = new Rig();
        Assert.Equal(0, r.Run(out _));
        // nothing to do
        Assert.Equal(0, r.Run(out var o));
        Assert.Contains("0 made", o);
        Assert.False(File.Exists(Mark(r)));
        Assert.Equal(0, Pack(r, out _));
        // nothing to do needs no Wwise, so a PC without it can still pack voice files that are made
        var wwiseRoot = r.Env.Vars["WWISEROOT"];
        r.Env.Vars.Remove("WWISEROOT");
        Assert.Equal(0, r.Run(out var none));
        Assert.Contains("0 to make, 2 unchanged", none);
        Assert.False(File.Exists(Mark(r)));
        Assert.Equal(0, Pack(r, out _));
        r.Env.Vars["WWISEROOT"] = wwiseRoot;
        // stopped before anything on disk changes: a new take waits, and there is still no mark
        r.Wav("npcfmyvoice", "0001A2B3", "a new take");
        foreach (var (option, value) in new[] { ("--checker", Path.Combine(r.T.Path, "no-checker.exe")), ("--game", Path.Combine(r.T.Path, "no-game")), ("--masters-dir", Path.Combine(r.T.Path, "no-masters")) })
        {
            var sw = new StringWriter();
            var args = new List<string> { "voice", r.Sfmod, option, value };
            if (option != "--game") args.AddRange(new[] { "--game", r.Game });
            Assert.Equal(ExitCodes.BadInput, App.Run(args.ToArray(), r.Env, sw));
            Assert.False(File.Exists(Mark(r)), sw.ToString());
        }
        Assert.Equal(0, Pack(r, out _));
        Assert.Equal("wem of wav one", r.Packed["MyMod - Main.ba2"].Files[@"Sound\Voice\MyMod.esm\npcfmyvoice\0001A2B3.wem"]);
        // a bad project file
        var json = File.ReadAllText(r.Sfmod);
        File.WriteAllText(r.Sfmod, "{");
        Assert.Equal(ExitCodes.BadInput, r.Run(out _));
        File.WriteAllText(r.Sfmod, json);
        Assert.False(File.Exists(Mark(r)));
        Assert.Equal(0, Pack(r, out _));
    }

    // 0.12.0: voice had listed the lines and left no mark, so pack and zip by themselves shipped the old take and ended OK
    [Theory]
    [InlineData("a mistyped --wwise", "there is no WwiseConsole.exe there", true)]
    [InlineData("no Wwise", "Audiokinetic Wwise wasn't found", true)]
    [InlineData("no Creation Kit Wwise project", "the Creation Kit's Wwise project isn't at", false)]
    public void AVoiceRunThatFindsNoWwiseWithANewTakeWaitingStopsPack(string how, string says, bool wwise)
    {
        using var r = new Rig();
        Assert.Equal(0, r.Run(out _));
        Assert.Equal(0, Pack(r, out _));
        r.Wav("npcfmyvoice", "0001A2B3", "a new take");
        var wwiseRoot = r.Env.Vars["WWISEROOT"];
        var project = Path.Combine(r.Game, "Tools", "wwise", "Starfield", "Starfield.wproj");
        var more = Array.Empty<string>();
        if (how == "a mistyped --wwise") more = new[] { "--wwise", Path.Combine(r.T.Path, "Wwize") };
        else if (wwise) r.Env.Vars.Remove("WWISEROOT");
        else File.Delete(project);

        Assert.Equal(ExitCodes.BadInput, r.Run(out var o, more));
        Assert.Contains(says, o);
        Assert.True(File.Exists(Mark(r)), o);
        RefusedByTheMark(r);
        Assert.Equal(ExitCodes.BadInput, Pack(r, out var refused));
        Assert.Contains("--wwise <folder>", refused);
        var zip = new StringWriter();
        Assert.True(App.Run(new[] { "zip", r.Sfmod }, r.Env, zip) == 0, zip.ToString());
        Assert.Contains("WARNING  the last voice step didn't end OK", zip.ToString());

        if (wwise) r.Env.Vars["WWISEROOT"] = wwiseRoot;
        else File.WriteAllText(project, "made-up tool");
        Assert.Equal(0, r.Run(out var again));
        Assert.False(File.Exists(Mark(r)), again);
        Assert.Equal(0, Pack(r, out _));
        Assert.Equal("wem of a new take", r.Packed["MyMod - Main.ba2"].Files[@"Sound\Voice\MyMod.esm\npcfmyvoice\0001A2B3.wem"]);
    }

    // the author takes the new recording away again: voice has nothing to make, needs no Wwise and clears the mark
    [Fact]
    public void TakingTheNewRecordingAwayAgainClearsTheMarkWithoutWwise()
    {
        using var r = new Rig();
        Assert.Equal(0, r.Run(out _));
        r.Wav("npcfmyvoice", "0001A2B3", "a new take");
        r.Env.Vars.Remove("WWISEROOT");
        Assert.Equal(ExitCodes.BadInput, r.Run(out _));
        Assert.True(File.Exists(Mark(r)));

        r.Wav("npcfmyvoice", "0001A2B3", "wav one");
        Assert.Equal(0, r.Run(out var o));
        Assert.Contains("0 to make, 2 unchanged", o);
        Assert.False(File.Exists(Mark(r)), o);
        Assert.Equal(0, Pack(r, out _));
        Assert.Equal("wem of wav one", r.Packed["MyMod - Main.ba2"].Files[@"Sound\Voice\MyMod.esm\npcfmyvoice\0001A2B3.wem"]);
    }

    // the README says so: with voice.reuse, voice has copied recordings before it looks for Wwise
    [Fact]
    public void AVoiceRunThatReusedLinesAndThenFindsNoWwiseStopsPack()
    {
        using var r = ConsoleRig(out var masters);
        File.WriteAllText(r.Sfmod, File.ReadAllText(r.Sfmod).Replace("\"xbox\": true,", ""));
        r.Env.Vars.Remove("WWISEROOT");
        Assert.Equal(ExitCodes.BadInput, r.Run(out var o, "--masters-dir", masters));
        Assert.Contains("CANNOT MAKE VOICE", o);
        Assert.True(File.Exists(Mark(r)), o);
        Assert.Equal(ExitCodes.BadInput, Pack(r, out _));
    }

    [Fact]
    public void AMarkThatCantBeWrittenStopsVoiceBeforeAFileChanges()
    {
        using var r = new Rig();
        Assert.Equal(0, r.Run(out _));
        r.Wav("npcfmyvoice", "0001A2B3", "a new take");
        Directory.CreateDirectory(Mark(r));   // so the file can't be written there
        Assert.Equal(ExitCodes.BadInput, r.Run(out var o));
        Assert.Contains($"RESULT: CANNOT MAKE VOICE ({Mark(r)} can't be written", o);
        Assert.Equal("wem of wav one", File.ReadAllText(r.Data("npcfmyvoice", "0001A2B3.wem")));
    }

    [Fact]
    public void PackPutsTheConsoleCopiesInMainXboxAndMainPs()
    {
        using var r = ConsoleRig(out var masters);
        r.T.File(Path.Combine("mod", "Assets", "Textures", "MyMod", "skin.dds"), "made-up texture");
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        Assert.Equal(0, Pack(r, out var o));
        Assert.Contains("RESULT: OK", o);
        Assert.Contains("staged   4 console voice file(s)", o);
        const string voice = @"Sound\Voice\MyMod.esm\npcfmyvoice\";
        // the PC Main keeps the PC .wem; each console Main has its own WEM Opus copy of every one, and the same lip files
        var pc = r.Packed["MyMod - Main.ba2"].Files;
        Assert.Equal("wem of wav one", pc[voice + "0001A2B3.wem"]);
        foreach (var (ba2, platform) in new[] { ("MyMod - Main_xbox.ba2", "XboxCreation"), ("MyMod - Main_ps.ba2", "PS5Creation") })
        {
            var (args, files) = r.Packed[ba2];
            Assert.Equal(pc.Keys.Order(StringComparer.OrdinalIgnoreCase), files.Keys.Order(StringComparer.OrdinalIgnoreCase));
            Assert.StartsWith("RIFF", files[voice + "0001A2B3.wem"]);
            Assert.EndsWith($"{platform} wem of wav one", files[voice + "0001A2B3.wem"]);
            Assert.EndsWith($"{platform} wem of wav of her recording", files[voice + "0001A2B5.wem"]);
            Assert.EndsWith($"{platform} wem of wav of an old recording", files[voice + "0001A2B6.wem"]);
            Assert.Equal(pc[voice + "0001A2B3.ffxanim"], files[voice + "0001A2B3.ffxanim"]);
            // voice plays silent when stored compressed, on every platform
            Assert.Contains("-compression=None", args);
        }
        // the whole Creations set, as the hand-made one: Textures_ps is a copy of the PC textures
        var set = Directory.GetFiles(r.Mod("creations-out")).Select(Path.GetFileName).Where(n => !n!.StartsWith('.')).Order(StringComparer.Ordinal);
        Assert.Equal(new[] { "MyMod - Main.ba2", "MyMod - Main_ps.ba2", "MyMod - Main_xbox.ba2", "MyMod - Textures.ba2", "MyMod - Textures_ps.ba2", "MyMod - Textures_xbox.ba2", "MyMod.esm" }, set);
        Assert.Contains("copied   MyMod - Textures.ba2 as MyMod - Textures_ps.ba2", o);
        Assert.DoesNotContain("as MyMod - Main_ps.ba2", o);
        Assert.Contains("MyMod - Textures_ps.ba2", File.ReadAllText(r.Mod("creations-out", ".sf-mod-build-made")));
    }

    [Fact]
    public void PackRefusesAMissingConsoleCopy()
    {
        using var r = ConsoleRig(out var masters);
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        File.Delete(r.Console("data-ps", "MyMod.esm", "npcfmyvoice", "0001A2B5.wem"));
        Assert.Equal(ExitCodes.BadInput, Pack(r, out var o));
        Assert.Contains("RESULT: CANNOT PACK", o);
        Assert.Contains("0001A2B5.wem", o);
        Assert.Contains("no PlayStation copy", o);
        Assert.Contains("sf-mod-build voice", o);
        Assert.Equal(0, r.Ran("Archive2"));
    }

    // 0.9.0 (next step 3): a lone pack didn't check that the console copies were made for the PC .wem it packs, so a
    // changed PC .wem (a new recording in assets.source, or a voice run whose console step failed) shipped beside an
    // old console recording
    [Fact]
    public void PackRefusesConsoleCopiesMadeForAnotherPcWem()
    {
        using var r = ConsoleRig(out var masters);
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        Assert.Equal(0, Pack(r, out var o));
        // a new recording in assets.source, packed without a voice run
        r.T.File(Path.Combine("mod", "Assets", "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "0001A2B6.wem"), "a new recording");
        r.Env.Execs.Clear();
        Assert.Equal(ExitCodes.BadInput, Pack(r, out o));
        Assert.Contains("RESULT: CANNOT PACK", o);
        Assert.Contains("0001A2B6.wem", o);
        Assert.Contains("made for another PC .wem", o);
        Assert.Contains("sf-mod-build voice", o);
        Assert.Equal(0, r.Ran("Archive2"));
        // a voice run makes it again, and pack goes on
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        Assert.Equal(0, Pack(r, out o));
        // a voice run whose console step fails leaves a new PC .wem and the old console copies: pack refuses
        File.Delete(Path.Combine(r.T.Path, "bin", Fake.ExeName("vgmstream-cli")));
        r.Wav("npcfmyvoice", "0001A2B3", "wav one, new take");
        r.T.File(Path.Combine("mod", "Assets", "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "0001A2B6.wem"), "a third recording");
        Assert.Equal(ExitCodes.BadInput, r.Run(out _, "--masters-dir", masters));
        File.Delete(Mark(r));   // as a version before 0.12.1 left it: the older check still holds
        Assert.Equal(ExitCodes.BadInput, Pack(r, out o));
        Assert.Contains("0001A2B3.wem", o);
        Assert.Contains("made for another PC .wem", o);
    }

    [Fact]
    public void PackRefusesAConsoleCopyThatIsntOpus()
    {
        using var r = ConsoleRig(out var masters);
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        // a PC (Vorbis) .wem put where a console copy goes
        File.WriteAllBytes(r.Console("data-xbox", "MyMod.esm", "npcfmyvoice", "0001A2B4.wem"), Riff(0xFFFF, "a PC wem"));
        Assert.Equal(ExitCodes.BadInput, Pack(r, out var o));
        Assert.Contains("RESULT: CANNOT PACK", o);
        Assert.Contains("0001A2B4.wem", o);
        Assert.Contains("0xFFFF", o);
        Assert.Equal(0, r.Ran("Archive2"));
    }

    [Fact]
    public void PackWithXboxAndNoWemStillCopiesThePcMainForPlayStation()
    {
        using var r = new Rig("""
            { "plugin": "MyMod.esm", "version": "0.1.0", "builder": { "prebuilt": "Original/MyMod.esm" }, "xbox": true, "assets": { "source": "Assets" } }
            """);
        r.T.File(Path.Combine("mod", "Assets", "Meshes", "MyMod", "box.nif"), "made-up mesh");
        Assert.Equal(0, Pack(r, out var o));
        Assert.Contains("copied   MyMod - Main.ba2 as MyMod - Main_ps.ba2", o);
        Assert.False(r.Packed.ContainsKey("MyMod - Main_ps.ba2"));
        Assert.Contains("-compression=XBox", r.Packed["MyMod - Main_xbox.ba2"].Args);
    }

    [Fact]
    public void WithXboxTheLoaderRefusesASoundEffectWemAndAVoiceWemWithNoVoiceSection()
    {
        using var t = new TempDir();
        t.File(Path.Combine("Original", "MyMod.esm"));
        t.File(Path.Combine("Assets", "Sound", "FX", "MyMod", "boom.wem"), "a made-up sound effect");
        const string json = """{ "plugin": "MyMod.esm", "version": "0.1.0", "builder": { "prebuilt": "Original/MyMod.esm" }, "xbox": true, "assets": { "source": "Assets" } }""";
        var problems = new List<ProjectProblem>();
        Assert.Null(SfModProject.Load(t.File("sfmod.json", json), problems));
        Assert.Contains(problems, x => !x.IsWarning && x.Field.StartsWith("assets.source", StringComparison.Ordinal) && x.Problem.Contains("sound effect"));
        // without "xbox" it is fine: the PC plays a PC .wem
        problems.Clear();
        Assert.NotNull(SfModProject.Load(t.File("sfmod.json", json.Replace("\"xbox\": true", "\"xbox\": false")), problems));
        // a voice .wem with "xbox" needs a voice section to make its console copies
        File.Delete(Path.Combine(t.Path, "Assets", "Sound", "FX", "MyMod", "boom.wem"));
        t.File(Path.Combine("Assets", "Sound", "Voice", "MyMod.esm", "npcfmyvoice", "0001A2B6.wem"), "an old recording");
        problems.Clear();
        Assert.Null(SfModProject.Load(t.File("sfmod.json", json), problems));
        Assert.Contains(problems, x => !x.IsWarning && x.Field == "assets.source" && x.Fix.Contains("\"voice\": {}"));
        problems.Clear();
        Assert.NotNull(SfModProject.Load(t.File("sfmod.json", json.Replace("\"xbox\": true", "\"xbox\": true, \"voice\": {}")), problems));
    }

    [Fact]
    public void ValidateNamesEveryConsoleArchiveAndTheConsoleVoice()
    {
        using var r = ConsoleRig(out var masters);
        r.T.File(Path.Combine("mod", "Assets", "Textures", "MyMod", "skin.dds"), "made-up texture");
        Assert.Equal(0, r.Run(out _, "--masters-dir", masters));
        var sw = new StringWriter();
        Assert.Equal(0, App.Run(new[] { "validate", r.Sfmod }, r.Env, sw));
        var o = sw.ToString();
        var xbox = o.Split('\n').Single(l => l.StartsWith("xbox:", StringComparison.Ordinal));
        foreach (var name in new[] { "Main_xbox", "Main_ps", "Textures_xbox", "Textures_ps" })
            Assert.Contains($"\"MyMod - {name}.ba2\"", xbox);
        Assert.Contains("console voice: yes (4 file(s) in", xbox);
        // a section with neither WAVs nor reuse only makes the console copies; it isn't "reuse only"
        File.WriteAllText(r.Sfmod, XboxJson.Replace("\"source\": \"Voice\", \"reuse\": [ { \"from\": \"HelperCrew.esm\" } ] ", ""));
        sw = new StringWriter();
        Assert.Equal(0, App.Run(new[] { "validate", r.Sfmod }, r.Env, sw));
        Assert.DoesNotContain("reuse only", sw.ToString());
        Assert.Contains("console copies of the voice .wem in assets.source only", sw.ToString());
    }

    [Fact]
    public void WemFormatReadsTheFmtTag()
    {
        using var t = new TempDir();
        Assert.Equal((ushort)0x3041, Voice.WemFormat(Write(t, "a.wem", Riff(0x3041, "x"))));
        Assert.Equal((ushort)0xFFFF, Voice.WemFormat(Write(t, "b.wem", Riff(0xFFFF, "x"))));
        Assert.Null(Voice.WemFormat(t.File("c.wem", "not a riff file")));
        static string Write(TempDir t, string name, byte[] bytes)
        {
            var p = Path.Combine(t.Path, name);
            File.WriteAllBytes(p, bytes);
            return p;
        }
    }

    // ---- 0.10.0: voice.spoken, the words LipGenerator gets when the subtitle differs ----

    static string SpokenJson(string spoken, string more = "") => """
        {
          "plugin": "MyMod.esm",
          "version": "0.1.0",
          "builder": { "prebuilt": "Original/MyMod.esm" },
          "voice": { "source": "Voice", MORE"spoken": SPOKEN }
        }
        """.Replace("MORE", more).Replace("SPOKEN", spoken);

    [Fact]
    public void ASpokenTextGoesToLipGeneratorInsteadOfTheSubtitle()
    {
        using var r = new Rig(SpokenJson("""{ "npcfmyvoice/0001a2b3": "Eighteen thousand credits." }"""));
        r.Tsv = r.Tsv.Replace("Hello there.", "18,000 credits.");
        Assert.Equal(0, r.Run(out var o));
        Assert.Contains(r.LipArgs, a => a.Contains("\"Eighteen thousand credits.\""));
        Assert.DoesNotContain(r.LipArgs, a => a.Contains("18,000"));
        // the other line keeps its subtitle, and the list of lines keeps the plugin's text
        Assert.Contains(r.LipArgs, a => a.Contains("She said 'run'."));
        Assert.Contains("18,000 credits.", File.ReadAllText(r.Mod(".build", "voice", "lines.tsv")));
        Assert.Contains("spoken   1 line(s) get their lip file from voice.spoken", o);
        Assert.DoesNotContain("WARNING", o);
    }

    [Fact]
    public void OnlyTheLineWhoseSpokenTextChangedIsMadeAgain()
    {
        using var r = new Rig();
        Assert.Equal(0, r.Run(out _));
        File.WriteAllText(r.Sfmod, SpokenJson("""{ "npcfmyvoice/0001A2B3": "Hello, there." }"""));
        Assert.Equal(0, r.Run(out var o));
        Assert.Contains("1 to make, 1 unchanged", o);
        Assert.Equal(0, r.Run(out o));
        Assert.Contains("0 to make, 2 unchanged", o);
        // taking the entry out goes back to the subtitle
        File.WriteAllText(r.Sfmod, Json);
        r.LipArgs.Clear();
        Assert.Equal(0, r.Run(out o));
        Assert.Contains("1 to make, 1 unchanged", o);
        Assert.Contains("Hello there.", Assert.Single(r.LipArgs));
    }

    [Fact]
    public void ASpokenTextGivesALineWithNoSubtitleALipFile()
    {
        using var r = new Rig(SpokenJson("""{ "npcfmyvoice/0001A2B5": "Ahh." }"""));
        r.Tsv += Row("npcfmyvoice", "0001A2B5", "");
        r.Wav("npcfmyvoice", "0001A2B5", "a sigh");
        Assert.Equal(0, r.Run(out var o));
        Assert.DoesNotContain("have no text", o);
        Assert.True(File.Exists(r.Data("npcfmyvoice", "0001A2B5.ffxanim")));
    }

    [Fact]
    public void ASpokenEntryForAReplacedLineNamesTheMaster()
    {
        using var r = new Rig(SpokenJson("""{ "HelperCrew.esm/npcfmyvoice/0001A2B3": "Two hundred." }""", "\"replace\": [\"HelperCrew.esm\"], "));
        r.Masters("Starfield.esm", "HelperCrew.esm");
        var masters = r.T.Dir("masters");
        r.T.File(Path.Combine("masters", "HelperCrew.esm"), "made-up master");
        r.PluginTsv["HelperCrew.esm"] = Header + Row("npcfmyvoice", "0001A2B3", "200.");
        r.T.File(Path.Combine("mod", "Voice", "Sound", "Voice", "HelperCrew.esm", "npcfmyvoice", "0001A2B3.wav"), "new take of hers");
        Assert.Equal(0, r.Run(out var o, "--masters-dir", masters));
        Assert.Contains(r.LipArgs, a => a.Contains("Two hundred."));
        // my own line with the same number keeps its own words
        Assert.Contains(r.LipArgs, a => a.Contains("Hello there."));
        Assert.DoesNotContain("WARNING", o);
    }

    [Fact]
    public void ASpokenEntryThatMatchesNoLineIsAWarningInVoiceAndOneWithNoWavInValidate()
    {
        using var r = new Rig(SpokenJson("""{ "npcfmyvoice/0001A2B3": "Hi.", "npcfmyvoice/000000EE": "No WAV.", "npcfmyvoice/000000FF": "No line." }"""));
        r.Wav("npcfmyvoice", "000000FF", "a WAV of no line");
        Assert.Equal(0, r.Run(out var o));
        Assert.Contains("WARNING  2 voice.spoken entries match no line with a WAV and aren't used: npcfmyvoice/000000EE, npcfmyvoice/000000FF.", o);
        Assert.Contains("spoken   1 line(s)", o);
        var sw = new StringWriter();
        Assert.Equal(0, App.Run(new[] { "validate", r.Sfmod }, r.Env, sw));
        Assert.Contains("voice.spoken.npcfmyvoice/000000EE: there is no WAV", sw.ToString());
        Assert.DoesNotContain("voice.spoken.npcfmyvoice/0001A2B3", sw.ToString());
        Assert.Contains("spoken text for 3 line(s)", sw.ToString());
        Assert.Contains("RESULT: OK (with 1 WARNING(S)", sw.ToString());
    }

    [Theory]
    [InlineData("[]", "voice.spoken", "not an object")]
    [InlineData("{ \"0001A2B3\": \"Hi.\" }", "voice.spoken.0001A2B3", "isn't a line")]
    [InlineData("{ \"npcfmyvoice/1A2B3\": \"Hi.\" }", "voice.spoken.npcfmyvoice/1A2B3", "isn't a line")]
    [InlineData("{ \"npcfmyvoice/0001A2B3\": \"  \" }", "voice.spoken.npcfmyvoice/0001A2B3", "no words")]
    [InlineData("{ \"npcfmyvoice/0001A2B3\": 18000 }", "voice.spoken.npcfmyvoice/0001A2B3", "no words")]
    [InlineData("{ \"npcfmyvoice/0001A2B3\": \"Hi.\\nThere.\" }", "voice.spoken.npcfmyvoice/0001A2B3", "line break")]
    [InlineData("{ \"npcfmyvoice/0001A2B3\": \"Hi.\", \"NPCFMYVOICE\\\\0001a2b3\": \"Hey.\" }", "voice.spoken.NPCFMYVOICE\\0001a2b3", "given twice")]
    [InlineData("{ \"HelperCrew.esm/npcfmyvoice/0001A2B3\": \"Hi.\" }", "voice.spoken.HelperCrew.esm/npcfmyvoice/0001A2B3", "isn't in voice.replace")]
    public void BadSpokenEntriesAreProblems(string spoken, string field, string expected)
    {
        using var r = new Rig(SpokenJson(spoken));
        var problems = new List<ProjectProblem>();
        Assert.Null(SfModProject.Load(r.Sfmod, problems));
        Assert.Contains(problems, x => !x.IsWarning && x.Field == field && x.Problem.Contains(expected));
    }

    /// <summary>0.12.1: both warnings about a replaced master's line name the master, as voice.spoken needs it, and its own list.</summary>
    [Fact]
    public void WarningsAboutAReplacedLineNameItsMasterAndItsList()
    {
        using var r = new Rig(SpokenJson("""{ "helpercrew.esm/npcfmyvoice/000000EE": "No such line.", "npcfmyvoice/000000FF": "Nor this." }""", "\"replace\": [\"HelperCrew.esm\"], "));
        r.Masters("Starfield.esm", "HelperCrew.esm");
        var masters = r.T.Dir("masters");
        r.T.File(Path.Combine("masters", "HelperCrew.esm"), "made-up master");
        r.PluginTsv["HelperCrew.esm"] = Header + Row("npcfmyvoice", "0001A2B3", "");
        r.T.File(Path.Combine("mod", "Voice", "Sound", "Voice", "HelperCrew.esm", "npcfmyvoice", "0001A2B3.wav"), "a sigh of hers");
        Assert.True(r.Run(out var o, "--masters-dir", masters) == 0, o);
        var noText = Assert.Single(o.Split('\n'), l => l.Contains("have no text"));
        Assert.Contains(": HelperCrew.esm\\npcfmyvoice\\0001A2B3. Fix", noText);
        var unused = Assert.Single(o.Split('\n'), l => l.Contains("voice.spoken entries match no line"));
        Assert.Contains($"(the voice-lines lists are {r.Mod(".build", "voice", "lines-HelperCrew.esm.tsv")} and {r.Mod(".build", "voice", "lines.tsv")})", unused);

        // the key the first warning shows works in voice.spoken, and then only my own line's entry is left unused
        File.WriteAllText(r.Sfmod, SpokenJson("""{ "HelperCrew.esm\\npcfmyvoice\\0001A2B3": "Ahh.", "npcfmyvoice/000000FF": "Nor this." }""", "\"replace\": [\"HelperCrew.esm\"], "));
        Assert.True(r.Run(out o, "--masters-dir", masters) == 0, o);
        Assert.DoesNotContain("have no text", o);
        Assert.Contains(r.LipArgs, a => a.Contains("Ahh."));
        Assert.Contains($"(the voice-lines list is {r.Mod(".build", "voice", "lines.tsv")})", Assert.Single(o.Split('\n'), l => l.Contains("voice.spoken entry matches no line")));
    }
}
