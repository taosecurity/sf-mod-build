using System.Text.RegularExpressions;
using Xunit;

namespace SfModBuild.Tests;

// 0.12.1: pack, zip and kit run by themselves after a failed or killed plugin step took the plugin it left and ended OK
public partial class PluginPackTests
{
    const string AfterPluginAndKit = "\"steps\": { \"afterPlugin\": [[\"python\", \"patch.py\", \"{dist}\"]], \"afterPack\": [[\"python\", \"table.py\", \"{dist}\"]] }, \"kit\": { \"nexus\": { \"texts\": [\"store.txt\"] } }";

    static (TempDir T, string Sfmod, string Game, FakeHostEnv Env) SetupUnfinished()
    {
        var (t, sfmod, game, env) = Setup(WithSteps(AfterPluginAndKit));
        CompiledScripts(t);
        t.File(Path.Combine("bin", Fake.ExeName("python")));
        t.File(Path.Combine("mod", "store.txt"), "made-up text");
        env.Vars["SOURCE_DATE_EPOCH"] = "1796119200";
        return (t, sfmod, game, env);
    }

    /// <summary>A builder that writes the plugin and an .ini, a step that patches the plugin, and an Archive2 that makes
    /// a whole archive. how: "good"; "builder" (it writes both, then exits 1); "empties" (the same, but it empties dist
    /// first); "step" (the step exits 1 after its patch); "archive2" (it exits 1 after it wrote); "afterPack" (its command
    /// exits 1 with a table half written). written is called once one of them has written.</summary>
    static Func<string, string, string, ProcessResult> Steered(TempDir t, string how, Action<string>? written = null) => (exe, args, _) =>
    {
        var plugin = Mod(t, "dist", "MyMod.esm");
        if (args.StartsWith("table.py", StringComparison.Ordinal))
        {
            File.WriteAllText(Mod(t, "dist", "MyMod_table.txt"), "half");
            written?.Invoke("afterPack");
            if (how == "afterPack") return new ProcessResult(1, "");
            File.WriteAllText(Mod(t, "dist", "MyMod_table.txt"), "whole");
            return new ProcessResult(0, "");
        }
        switch (Path.GetFileNameWithoutExtension(exe).ToLowerInvariant())
        {
            case "dotnet":
                if (how == "empties") foreach (var f in Directory.GetFiles(Mod(t, "dist"))) File.Delete(f);
                File.WriteAllText(plugin, how is "builder" or "empties" ? "rejected" : "good");
                File.WriteAllText(Mod(t, "dist", "MyMod.ini"), "made-up ini");
                written?.Invoke("builder");
                return new ProcessResult(how is "builder" or "empties" ? 1 : 0, "");
            case "python":
                File.AppendAllText(plugin, " and patched");
                File.WriteAllText(Mod(t, "dist", "MyMod_step.txt"), "made by the step");
                written?.Invoke("step");
                return new ProcessResult(how == "step" ? 1 : 0, "");
            case "archive2":
                File.WriteAllText(Mod(t, "dist", "MyMod - Main.ba2"), Fake.Ba2("made-up"));
                written?.Invoke("archive2");
                return new ProcessResult(how == "archive2" ? 1 : 0, "");
            default:
                return new ProcessResult(0, "");
        }
    };

    static void RunOk(FakeHostEnv env, params string[] args)
    {
        var code = RunApp(env, out var output, args);
        Assert.True(code == ExitCodes.Ok, output);
    }

    /// <summary>plugin, pack and zip, all OK. Returns the zip's SHA-256.</summary>
    static string GoodBuild(TempDir t, string sfmod, string game, FakeHostEnv env)
    {
        env.ExecResult = Steered(t, "good");
        RunOk(env, "plugin", sfmod, "--game", game);
        RunOk(env, "pack", sfmod, "--game", game);
        RunOk(env, "zip", sfmod);
        return Zip.Sha256(Mod(t, "MyMod-0.1.0.zip"));
    }

    static void AssertRefusedUntilPluginEndsOk(TempDir t, string sfmod, string game, FakeHostEnv env, string tested)
    {
        var mark = Mod(t, "dist", Common.UnfinishedFile);
        Assert.True(File.Exists(mark));
        env.Execs.Clear();
        env.ExecResult = Steered(t, "good");
        var kit = new[] { "kit", sfmod, "--site", "nexus", "--tested", tested, "--out", Mod(t, "up") };
        foreach (var (command, said) in new[] { (new[] { "pack", sfmod, "--game", game }, "CANNOT PACK"), (new[] { "zip", sfmod }, "CANNOT ZIP"), (kit, "CANNOT MAKE THE KIT") })
        {
            var code = RunApp(env, out var refused, command);
            Assert.True(code == ExitCodes.BadInput, refused);
            Assert.Contains($"RESULT: {said} (the last plugin step didn't end OK", refused);
            Assert.Contains(mark, refused);
            Assert.Contains("run sf-mod-build plugin until it ends OK", refused);
        }
        Assert.DoesNotContain(env.Execs, x => x.Exe.EndsWith("Archive2.exe"));
        Assert.Equal(tested, Zip.Sha256(Mod(t, "MyMod-0.1.0.zip")));
        Assert.False(Directory.Exists(Mod(t, "up")));

        // the author deletes nothing by hand: the same steps again clear it, and the same files give the same zip
        Assert.Equal(tested, GoodBuild(t, sfmod, game, env));
        RunOk(env, kit);
        Assert.False(File.Exists(mark));
        using var zip = System.IO.Compression.ZipFile.OpenRead(Mod(t, "MyMod-0.1.0.zip"));
        Assert.Equal(new[] { "MyMod - Main.ba2", "MyMod.esm", "MyMod.ini", "MyMod_step.txt", "MyMod_table.txt" }, zip.Entries.Select(e => e.FullName));
    }

    [Theory]
    [InlineData("builder")]
    [InlineData("empties")]
    [InlineData("step")]
    public void PackZipAndKitRefuseWhatAFailedPluginStepLeft(string how)
    {
        var (t, sfmod, game, env) = SetupUnfinished();
        using (t)
        {
            var tested = GoodBuild(t, sfmod, game, env);
            env.ExecResult = Steered(t, how);
            Assert.Equal(ExitCodes.Failed, RunApp(env, out var output, "plugin", sfmod, "--game", game));
            // there is a plugin, so the result can't say that it wasn't built
            Assert.True(File.Exists(Mod(t, "dist", "MyMod.esm")));
            Assert.DoesNotContain("the plugin wasn't built", output);
            AssertRefusedUntilPluginEndsOk(t, sfmod, game, env, tested);
        }
    }

    // a killed run writes nothing more, so dist stays as it was then: no made list, and files only the builder or the
    // step can name
    [Theory]
    [InlineData("builder")]
    [InlineData("step")]
    public void PackZipAndKitRefuseWhatAKilledPluginStepLeft(string at)
    {
        var (t, sfmod, game, env) = SetupUnfinished();
        using (t)
        {
            var tested = GoodBuild(t, sfmod, game, env);
            var left = new Dictionary<string, byte[]>();
            env.ExecResult = Steered(t, "good", who =>
            {
                if (who == at) foreach (var f in Directory.GetFiles(Mod(t, "dist"))) left[f] = File.ReadAllBytes(f);
            });
            RunOk(env, "plugin", sfmod, "--game", game);
            foreach (var f in Directory.GetFiles(Mod(t, "dist"))) File.Delete(f);
            foreach (var (f, bytes) in left) File.WriteAllBytes(f, bytes);
            AssertRefusedUntilPluginEndsOk(t, sfmod, game, env, tested);
        }
    }

    /// <summary>Runs pack as if it had been killed once the program at has written: dist as it was then.</summary>
    static void KillPack(TempDir t, string sfmod, string game, FakeHostEnv env, string at)
    {
        var left = new Dictionary<string, byte[]>();
        env.ExecResult = Steered(t, "good", who =>
        {
            if (who == at) foreach (var f in Directory.GetFiles(Mod(t, "dist"))) left[f] = File.ReadAllBytes(f);
        });
        RunOk(env, "pack", sfmod, "--game", game);
        foreach (var f in Directory.GetFiles(Mod(t, "dist"))) File.Delete(f);
        foreach (var (f, bytes) in left) File.WriteAllBytes(f, bytes);
        env.ExecResult = Steered(t, "good");
    }

    // 0.4.0 to 0.12.0: zip took what a failed steps.afterPack command had left half done, and kit took that zip
    [Theory]
    [InlineData("archive2", false)]
    [InlineData("afterPack", false)]
    [InlineData("archive2", true)]
    [InlineData("afterPack", true)]
    public void ZipAndKitRefuseWhatAFailedOrKilledPackLeft(string at, bool killed)
    {
        foreach (var next in new[] { "pack", "plugin" })
        {
            var (t, sfmod, game, env) = SetupUnfinished();
            using (t)
            {
                var tested = GoodBuild(t, sfmod, game, env);
                RunOk(env, "plugin", sfmod, "--game", game);
                if (killed) KillPack(t, sfmod, game, env, at);
                else
                {
                    env.ExecResult = Steered(t, at);
                    Assert.Equal(ExitCodes.Failed, RunApp(env, out _, "pack", sfmod, "--game", game));
                    env.ExecResult = Steered(t, "good");
                }
                var kit = new[] { "kit", sfmod, "--site", "nexus", "--tested", tested, "--out", Mod(t, "up") };
                foreach (var command in new[] { new[] { "zip", sfmod }, kit })
                {
                    Assert.Equal(ExitCodes.BadInput, RunApp(env, out var refused, command));
                    Assert.Contains("(the last pack step didn't end OK", refused);
                    Assert.Contains("run sf-mod-build pack until it ends OK", refused);
                }
                Assert.Equal(tested, Zip.Sha256(Mod(t, "MyMod-0.1.0.zip")));

                // nothing is deleted by hand: pack may run again, and so may plugin, whose dist holds the command's file
                RunOk(env, next, sfmod, "--game", game);
                if (next == "plugin") Assert.False(File.Exists(Mod(t, "dist", "MyMod_table.txt")));
                RunOk(env, "pack", sfmod, "--game", game);
                Assert.False(File.Exists(Mod(t, "dist", Common.UnfinishedFile)));
                RunOk(env, "zip", sfmod);
                Assert.Equal(tested, Zip.Sha256(Mod(t, "MyMod-0.1.0.zip")));
                RunOk(env, "plugin", sfmod, "--game", game);
            }
        }
    }

    [Fact]
    public void APackThatStopsBeforeItChangesDistLeavesNoMarkAndKeepsPluginsMark()
    {
        var (t, sfmod, game, env) = SetupUnfinished();
        using (t)
        {
            var mark = Mod(t, "dist", Common.UnfinishedFile);
            GoodBuild(t, sfmod, game, env);
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out _, "pack", sfmod, "--game", t.Dir("no game here")));
            Assert.False(File.Exists(mark));
            RunOk(env, "zip", sfmod);

            env.ExecResult = Steered(t, "builder");
            Assert.Equal(ExitCodes.Failed, RunApp(env, out _, "plugin", sfmod, "--game", game));
            var said = File.ReadAllText(mark);
            env.ExecResult = Steered(t, "good");
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out _, "pack", sfmod, "--game", game));
            Assert.Equal(said, File.ReadAllText(mark));
        }
    }

    // a dist filled by hand has no made list, as after a killed plugin run, whose dist plugin empties
    [Theory]
    [InlineData("archive2")]
    [InlineData("afterPack")]
    public void AKilledPackNeverMakesPluginDeleteTheUsersFiles(string at)
    {
        var (t, sfmod, game, env) = SetupUnfinished();
        using (t)
        {
            t.File(Path.Combine("mod", "dist", "MyMod.esm"), "by hand");
            var mine = t.File(Path.Combine("mod", "dist", "my notes.txt"), "the user's");
            KillPack(t, sfmod, game, env, at);
            foreach (var _ in new[] { 1, 2 })
            {
                Assert.Equal(ExitCodes.BadInput, RunApp(env, out var output, "plugin", sfmod, "--game", game));
                Assert.Contains("holds \"my notes.txt\", which", output);   // and not the killed command's file
                Assert.Equal("the user's", File.ReadAllText(mine));
                Assert.Equal("by hand", File.ReadAllText(Mod(t, "dist", "MyMod.esm")));
            }
        }
    }

    [Fact]
    public void PacksMarkNeverReachesTheCreationsSet()
    {
        var (t, sfmod, game, env) = Setup(WithSteps("\"xbox\": true"));
        using (t)
        {
            CompiledScripts(t);
            t.File(Path.Combine("mod", "dist", "MyMod.esm"), "made-up plugin");
            env.ExecResult = FakeArchive2;
            RunOk(env, "pack", sfmod, "--game", game);
            Assert.True(File.Exists(Mod(t, "creations-out", "MyMod.esm")));
            Assert.False(File.Exists(Mod(t, "creations-out", Common.UnfinishedFile)));
            RunOk(env, "pack", sfmod, "--game", game);
        }
    }

    [Fact]
    public void AFileTheUserPutInDistAfterAFailedPluginStepIsKept()
    {
        var (t, sfmod, game, env) = SetupUnfinished();
        using (t)
        {
            env.ExecResult = Steered(t, "builder");
            Assert.Equal(ExitCodes.Failed, RunApp(env, out _, "plugin", sfmod, "--game", game));
            var mine = t.File(Path.Combine("mod", "dist", "my notes.txt"), "the user's");
            env.ExecResult = Steered(t, "good");
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out var output, "plugin", sfmod, "--game", game));
            Assert.Contains("holds \"my notes.txt\", which", output);
            Assert.Equal("the user's", File.ReadAllText(mine));
            Assert.Equal("rejected", File.ReadAllText(Mod(t, "dist", "MyMod.esm")));
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out _, "zip", sfmod));
        }
    }

    [Fact]
    public void APluginStepThatStopsBeforeItChangesDistDoesntStopZip()
    {
        var (t, sfmod, game, env) = SetupUnfinished();
        using (t)
        {
            GoodBuild(t, sfmod, game, env);
            var mine = t.File(Path.Combine("mod", "dist", "my notes.txt"), "the user's");
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out _, "plugin", sfmod, "--game", game));
            File.Delete(mine);
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out _, "plugin", sfmod, "--game", t.Dir("no game here")));
            Assert.False(File.Exists(Mod(t, "dist", Common.UnfinishedFile)));
            RunOk(env, "zip", sfmod);
        }
    }

    [Fact]
    public void AMarkThatCantBeDeletedStopsPlugin()
    {
        if (!OperatingSystem.IsWindows()) return; // an open file blocks its delete only on Windows
        var (t, sfmod, game, env) = Setup();
        using (t)
        {
            FileStream? open = null;
            env.ExecResult = (exe, args, wd) =>
            {
                open = new FileStream(Mod(t, "dist", Common.UnfinishedFile), FileMode.Open, FileAccess.Read, FileShare.Read);
                return FakeDotnet(exe, args, wd);
            };
            var code = RunApp(env, out var output, "plugin", sfmod, "--game", game);
            open!.Dispose();
            Assert.Equal(ExitCodes.BadInput, code);
            Assert.Contains("can't be deleted", output);
            Assert.Single(output.Split('\n'), l => l.StartsWith("RESULT:"));
        }
    }

    [Fact]
    public void ALinkInTheMarksPlaceIsReplacedAndItsTargetKept()
    {
        var (t, sfmod, game, env) = Setup();
        using (t)
        {
            var target = t.File("outside.txt", "the user's");
            t.Dir(Path.Combine("mod", "dist"));
            var mark = Mod(t, "dist", Common.UnfinishedFile);
            try { File.CreateSymbolicLink(mark, target); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; } // this account can't make links; Linux tests it
            env.ExecResult = (_, _, _) => new ProcessResult(1, "");
            Assert.Equal(ExitCodes.Failed, RunApp(env, out _, "plugin", sfmod, "--game", game));
            Assert.Equal("the user's", File.ReadAllText(target));
            Assert.Null(new FileInfo(mark).LinkTarget);
        }
    }
}

// The family table (the same one is in NOTES.md, 0.12.1): each step failed and each step killed, then voice, pack, zip and
// kit by themselves. "ok" means it ended OK with nothing the stopped step left.
public partial class VoiceTests
{
    const string Rejected = "rejected";

    const string FamilyJson = """
        {
          "plugin": "MyMod.esm",
          "version": "0.1.0",
          "scripts": { "source": "Scripts/Source", "namespaces": ["MYM"] },
          "builder": { "project": "Builder", "args": ["{dist}"] },
          "voice": { "source": "Voice" },
          "steps": { "afterPlugin": [["python", "patch.py", "{dist}"]], "afterPack": [["python", "table.py", "{dist}"]] },
          "kit": { "nexus": { "texts": ["store.txt"] } }
        }
        """;

    /// <summary>The whole mod folder as bytes, to put back what a killed run left.</summary>
    static Dictionary<string, byte[]> Snapshot(Rig r) =>
        Directory.GetFiles(r.Mod(), "*", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllBytes);

    static void PutBack(Rig r, Dictionary<string, byte[]> files)
    {
        Directory.Delete(r.Mod(), recursive: true);
        foreach (var (f, bytes) in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(f)!);
            File.WriteAllBytes(f, bytes);
        }
    }

    static bool Holds(string file) => File.ReadAllText(file).Contains(Rejected, StringComparison.Ordinal);

    /// <summary>Every program writes good files, except the one that is the step at: it writes a rejected one, then ends
    /// with an error, or, when killed is given, that is called with what the mod's folder holds then.</summary>
    static void Steer(Rig r, Func<string, string, string, ProcessResult> real, string? at, Action<Dictionary<string, byte[]>>? killed = null)
    {
        r.Env.ExecResult = (exe, args, dir) =>
        {
            var plugin = r.Mod("dist", "MyMod.esm");
            ProcessResult Done(string step, Action<string> write)
            {
                write(step == at ? Rejected : "good");
                if (step != at) return new ProcessResult(0, "");
                killed?.Invoke(Snapshot(r));
                return new ProcessResult(killed == null ? 1 : 0, "");
            }
            switch (Path.GetFileNameWithoutExtension(exe))
            {
                case "PapyrusCompiler":
                    return Done("compile", x =>
                    {
                        var pex = Path.Combine(Regex.Match(args, " -o=\"([^\"]+)\"").Groups[1].Value, "MYM", "Alpha.pex");
                        Directory.CreateDirectory(Path.GetDirectoryName(pex)!);
                        File.WriteAllText(pex, x + " pex");
                    });
                case "dotnet": return Done("plugin", x => File.WriteAllText(plugin, x + " plugin"));
                case "python" when args.StartsWith("patch.py", StringComparison.Ordinal): return Done("steps.afterPlugin", x => File.AppendAllText(plugin, ", " + x + " patch"));
                case "python": return Done("steps.afterPack", x => File.WriteAllText(r.Mod("dist", "MyMod_table.txt"), x));
                case "sf-mod-check":
                    // the lines' texts come out of the plugin in dist
                    r.Tsv = Header + Row("npcfmyvoice", "0001A2B3", Holds(plugin) ? "A rejected line." : "Hello there.");
                    return real(exe, args, dir);
                case "LipGenerator":
                    // the voice step's Wwise file, from the WAV, is in place by now
                    return at == "voice" && killed == null ? new ProcessResult(1, "") : at == "voice" ? Done("voice", _ => real(exe, args, dir)) : real(exe, args, dir);
                case "Archive2":
                    real(exe, args, dir);
                    return Done("pack", x => File.WriteAllText(r.Mod("dist", "MyMod - Main.ba2"),
                        Fake.Ba2(x == Rejected || r.Packed["MyMod - Main.ba2"].Files.Values.Any(f => f.Contains(Rejected)) ? Rejected : "good")));
                default: return real(exe, args, dir);
            }
        };
    }

    static int Command(Rig r, string step, string tested, out string output)
    {
        var args = step switch
        {
            "zip" => new[] { step, r.Sfmod },
            "kit" => new[] { step, r.Sfmod, "--site", "nexus", "--tested", tested, "--out", r.Mod("up") },
            _ => new[] { step, r.Sfmod, "--game", r.Game },
        };
        var sw = new StringWriter();
        var code = App.Run(args, r.Env, sw);
        output = sw.ToString();
        return code;
    }

    /// <summary>What the command by itself ends with: "refuses", "ok", or "OK WITH WHAT WAS REJECTED".</summary>
    static string Ends(Rig r, string step, string tested)
    {
        var code = Command(r, step, tested, out var output);
        if (code == ExitCodes.BadInput) return "refuses";
        Assert.True(code == ExitCodes.Ok, output);
        bool wrong;
        if (step == "voice") wrong = Directory.GetFiles(r.Mod(".build", "voice", "data"), "*", SearchOption.AllDirectories).Any(Holds);
        else if (step == "pack") wrong = Directory.GetFiles(r.Mod("dist")).Any(Holds);
        else
        {
            using var zip = System.IO.Compression.ZipFile.OpenRead(r.Mod(step == "zip" ? "MyMod-0.1.0.zip" : Path.Combine("up", "MyMod-0.1.0.zip")));
            wrong = zip.Entries.Any(e => new StreamReader(e.Open()).ReadToEnd().Contains(Rejected, StringComparison.Ordinal));
        }
        return wrong ? "OK WITH WHAT WAS REJECTED" : "ok";
    }

    [Theory]
    [InlineData("compile", "voice ok, pack refuses, zip ok, kit ok")]
    [InlineData("plugin", "voice refuses, pack refuses, zip refuses, kit refuses")]
    [InlineData("steps.afterPlugin", "voice refuses, pack refuses, zip refuses, kit refuses")]
    [InlineData("voice", "pack refuses, zip ok, kit ok")]
    [InlineData("pack", "voice ok, pack ok, zip refuses, kit refuses")]
    [InlineData("steps.afterPack", "voice ok, pack ok, zip refuses, kit refuses")]
    public void NoStepByItselfEndsOkWithWhatAStoppedStepLeft(string stopped, string table)
    {
        foreach (var killed in new[] { false, true })
        {
            using var r = new Rig(FamilyJson);
            r.T.File(Path.Combine("mod", "Scripts", "Source", "MYM", "Alpha.psc"), "ScriptName MYM:Alpha extends Quest\n");
            r.T.File(Path.Combine("mod", "Builder", "Builder.csproj"), "<Project />");
            r.T.File(Path.Combine("mod", "store.txt"), "made-up text");
            foreach (var x in new[] { "dotnet", "python" }) r.T.File(Path.Combine("bin", Fake.ExeName(x)));
            r.Env.Vars["LOCALAPPDATA"] = r.Env.Vars["XDG_DATA_HOME"] = r.T.Dir("appdata");
            r.Env.Vars["SOURCE_DATE_EPOCH"] = "1796119200";
            ZipCheckBuildTests.CompileVanillaZip(r.Game);
            var real = r.Env.ExecResult!;
            string Build()
            {
                Steer(r, real, null);
                foreach (var step in new[] { "compile", "plugin", "voice", "pack", "zip" })
                    Assert.True(Command(r, step, "", out var output) == ExitCodes.Ok, output);
                return Zip.Sha256(r.Mod("MyMod-0.1.0.zip"));
            }
            var tested = Build();

            var wav = File.ReadAllText(r.Mod("Voice", "npcfmyvoice", "0001A2B3.wav"));
            if (stopped == "voice") r.Wav("npcfmyvoice", "0001A2B3", Rejected);
            Dictionary<string, byte[]>? left = null;
            Steer(r, real, stopped, killed ? files => left = files : null);
            var run = stopped switch { "steps.afterPlugin" => "plugin", "steps.afterPack" => "pack", _ => stopped };
            var code = Command(r, run, "", out var ran);
            Assert.True(code == (killed ? ExitCodes.Ok : ExitCodes.Failed), ran);
            left ??= Snapshot(r);
            Steer(r, real, null);
            var ends = new List<string>();
            foreach (var step in new[] { "voice", "pack", "zip", "kit" })
            {
                if (step == stopped && step == "voice") continue;   // the WAV is still the rejected one
                PutBack(r, left);
                ends.Add($"{step} {Ends(r, step, tested)}");
            }
            Assert.Equal($"{(killed ? "killed" : "failed")}: {table}", $"{(killed ? "killed" : "failed")}: {string.Join(", ", ends)}");

            // the way out is always the same: the steps again, with nothing deleted by hand
            PutBack(r, left);
            r.Wav("npcfmyvoice", "0001A2B3", wav);
            Assert.Equal(tested, Build());
        }
    }
}
