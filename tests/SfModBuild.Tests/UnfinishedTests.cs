using System.Text.RegularExpressions;
using Xunit;

namespace SfModBuild.Tests;

// 0.12.1: pack, zip and kit run by themselves after a failed or killed plugin step took the plugin it left and ended OK
public partial class PluginPackTests
{
    const string AfterPluginAndKit = "\"steps\": { \"afterPlugin\": [[\"python\", \"patch.py\", \"{dist}\"]], \"afterPack\": [[\"python\", \"table.py\", \"{dist}\"]] }, \"kit\": { \"nexus\": { \"texts\": [\"store.txt\"] } }";

    /// <summary>The mark of plugin and pack: beside dist, so a builder that empties dist can't delete it.</summary>
    static string Mark(TempDir t) => Mod(t, "dist-unfinished.txt");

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
                if (how.StartsWith("empties", StringComparison.Ordinal)) foreach (var f in Directory.GetFiles(Mod(t, "dist"))) File.Delete(f);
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

    /// <summary>named: the file a killed run made that no list has, so plugin names it and the author deletes it.</summary>
    static void AssertRefusedUntilPluginEndsOk(TempDir t, string sfmod, string game, FakeHostEnv env, string tested, string? named = null)
    {
        var mark = Mark(t);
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

        if (named != null)
        {
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out var stopped, "plugin", sfmod, "--game", game));
            Assert.Contains($"holds \"{named}\", which", stopped);
            File.Delete(Mod(t, "dist", named));
        }
        // the same steps again clear the mark, and the same files give the same zip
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

    // a killed run writes nothing more, so dist stays as it was then, with no made list: the next plugin run names what the
    // killed program made, and the author deletes it
    [Theory]
    [InlineData("builder", "good")]
    [InlineData("step", "good")]
    [InlineData("builder", "empties, then good")]
    [InlineData("step", "empties, then good")]
    public void PackZipAndKitRefuseWhatAKilledPluginStepLeft(string at, string how)
    {
        var (t, sfmod, game, env) = SetupUnfinished();
        using (t)
        {
            var tested = GoodBuild(t, sfmod, game, env);
            Kill(t, env, how, at, "plugin", sfmod, "--game", game);
            AssertRefusedUntilPluginEndsOk(t, sfmod, game, env, tested, at == "builder" ? "MyMod.ini" : "MyMod_step.txt");
        }
    }

    /// <summary>Runs a step as if it had been killed once the program at has written: dist and the mark as they were then.</summary>
    static void Kill(TempDir t, FakeHostEnv env, string how, string at, params string[] step)
    {
        var left = new Dictionary<string, byte[]>();
        IEnumerable<string> Files() => Directory.GetFiles(Mod(t, "dist")).Concat(new[] { Mark(t) }.Where(File.Exists));
        env.ExecResult = Steered(t, how, who =>
        {
            if (who == at) foreach (var f in Files()) left[f] = File.ReadAllBytes(f);
        });
        RunOk(env, step);
        foreach (var f in Files().ToList()) File.Delete(f);
        foreach (var (f, bytes) in left) File.WriteAllBytes(f, bytes);
        env.ExecResult = Steered(t, "good");
    }

    static void KillPack(TempDir t, string sfmod, string game, FakeHostEnv env, string at) => Kill(t, env, "good", at, "pack", sfmod, "--game", game);

    // between the kill and the next run the author puts files of their own in dist; 0.12.0 named them and stopped
    [Theory]
    [InlineData("plugin", "builder")]
    [InlineData("plugin", "step")]
    [InlineData("pack", "archive2")]
    [InlineData("pack", "afterPack")]
    public void AfterAKilledRunPluginNamesTheUsersFilesAndDeletesNothing(string step, string at)
    {
        var (t, sfmod, game, env) = SetupUnfinished();
        using (t)
        {
            var tested = GoodBuild(t, sfmod, game, env);
            RunOk(env, "plugin", sfmod, "--game", game);
            Kill(t, env, "good", at, step, sfmod, "--game", game);
            var mine = t.File(Path.Combine("mod", "dist", "my-notes.txt"), "the user's");
            var folder = t.File(Path.Combine("mod", "dist", "backup", "old.esm"), "the user's too");
            if (at == "archive2") RunOk(env, "pack", sfmod, "--game", game);   // it doesn't take them for the build's either
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out var output, "plugin", sfmod, "--game", game));
            // nothing can tell what the killed program made from the user's, so it is named too
            var killed = at switch { "builder" => "MyMod.ini", "step" => "MyMod_step.txt", "afterPack" => "MyMod_table.txt", _ => null };
            Assert.Contains($"holds {(killed != null ? $"\"{killed}\", " : "")}\"backup\" (a folder), \"my-notes.txt\", which", output);
            Assert.Contains("so nothing was deleted", output);
            Assert.Equal("the user's", File.ReadAllText(mine));
            Assert.Equal("the user's too", File.ReadAllText(folder));
            Assert.True(File.Exists(Mod(t, "dist", "MyMod.esm")));
            if (step == "plugin") Assert.Equal(ExitCodes.BadInput, RunApp(env, out _, "zip", sfmod));

            File.Delete(mine);
            Directory.Delete(Mod(t, "dist", "backup"), recursive: true);
            if (killed != null) File.Delete(Mod(t, "dist", killed));
            Assert.Equal(tested, GoodBuild(t, sfmod, game, env));
        }
    }

    // the mark held the names of earlier builds, so the next plugin run deleted the user's file without a word
    [Fact]
    public void AfterAKilledPluginAFileWithTheNameOfAnEarlierBuildsFileIsKept()
    {
        var (t, sfmod, game, env) = SetupUnfinished();
        using (t)
        {
            GoodBuild(t, sfmod, game, env);
            Kill(t, env, "good", "builder", "plugin", sfmod, "--game", game);
            var mine = t.File(Path.Combine("mod", "dist", "MyMod.ini"), "the user's");
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out var output, "plugin", sfmod, "--game", game));
            Assert.Contains("holds \"MyMod.ini\", which", output);
            Assert.Equal("the user's", File.ReadAllText(mine));
        }
    }

    // a slow afterPlugin command stopped in the first build: 0.12.0 had listed the builder's files by then
    [Fact]
    public void AfterAKilledAfterPluginCommandTheBuildersFilesAreKnown()
    {
        var (t, sfmod, game, env) = SetupUnfinished();
        using (t)
        {
            Kill(t, env, "good", "step", "plugin", sfmod, "--game", game);
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out var output, "plugin", sfmod, "--game", game));
            Assert.Contains("holds \"MyMod_step.txt\", which", output);   // and not the builder's MyMod.ini
            File.Delete(Mod(t, "dist", "MyMod_step.txt"));
            RunOk(env, "plugin", sfmod, "--game", game);
        }
    }

    // a builder that stopped writing a file: the name is the user's from then on. The next build deleted their file
    [Fact]
    public void AFileOfTheUsersWithTheNameOfOneAnEarlierBuildMadeIsKept()
    {
        var (t, sfmod, game, env) = SetupUnfinished();
        using (t)
        {
            GoodBuild(t, sfmod, game, env);
            var steered = env.ExecResult!;
            env.ExecResult = (exe, args, dir) =>
            {
                var r = steered(exe, args, dir);
                if (Path.GetFileNameWithoutExtension(exe) == "dotnet") File.Delete(Mod(t, "dist", "MyMod.ini"));
                return r;
            };
            RunOk(env, "plugin", sfmod, "--game", game);
            var mine = t.File(Path.Combine("mod", "dist", "MyMod.ini"), "the user's");
            RunOk(env, "pack", sfmod, "--game", game);
            RunOk(env, "zip", sfmod);
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out var output, "plugin", sfmod, "--game", game));
            Assert.Contains("holds \"MyMod.ini\", which", output);
            Assert.Equal("the user's", File.ReadAllText(mine));
        }
    }

    // a builder may need an empty output folder, or list or pack everything in it
    [Fact]
    public void TheBuilderFindsNothingOfAnEarlierBuildInDist()
    {
        var (t, sfmod, game, env) = SetupUnfinished();
        using (t)
        {
            GoodBuild(t, sfmod, game, env);
            var steered = env.ExecResult!;
            string[]? found = null;
            env.ExecResult = (exe, args, dir) =>
            {
                if (Path.GetFileNameWithoutExtension(exe) == "dotnet") found = Directory.GetFileSystemEntries(Mod(t, "dist"));
                return steered(exe, args, dir);
            };
            RunOk(env, "plugin", sfmod, "--game", game);
            Assert.Empty(found!);
        }
    }

    // pack ended OK, and zip then shipped the file the command had left half written: once a command has started, only a
    // new dist is sure to be clean, also when just the command's own script was corrected ("the same")
    [Theory]
    [InlineData("the same", false)]
    [InlineData("the same", true)]
    [InlineData("taken out", false)]
    [InlineData("taken out", true)]
    [InlineData("changed", false)]
    public void AFailedAfterPackCommandNeedsABuild(string what, bool killed)
    {
        var (t, sfmod, game, env) = SetupUnfinished();
        using (t)
        {
            var tested = GoodBuild(t, sfmod, game, env);
            RunOk(env, "plugin", sfmod, "--game", game);
            if (killed) KillPack(t, sfmod, game, env, "afterPack");
            else
            {
                env.ExecResult = Steered(t, "afterPack");
                Assert.Equal(ExitCodes.Failed, RunApp(env, out var failed, "pack", sfmod, "--game", game));
                Assert.Contains("and run sf-mod-build build.", failed);
                env.ExecResult = Steered(t, "good");
            }
            const string command = "[\"python\", \"table.py\", \"{dist}\"]";
            var json = File.ReadAllText(sfmod);
            Assert.Contains(command, json);
            if (what != "the same") File.WriteAllText(sfmod, json.Replace(command, what == "changed" ? "[\"python\", \"other.py\", \"{dist}\"]" : ""));
            // the mark holds no command: with a relative program that would be the full path of the mod's folder
            Assert.DoesNotContain("table.py", File.ReadAllText(Mark(t)));
            foreach (var step in new[] { new[] { "pack", sfmod, "--game", game }, new[] { "zip", sfmod }, new[] { "kit", sfmod, "--site", "nexus", "--tested", tested, "--out", Mod(t, "up") } })
            {
                Assert.Equal(ExitCodes.BadInput, RunApp(env, out var refused, step));
                Assert.Contains("(the last pack step didn't end OK in its steps.afterPack commands", refused);
                Assert.Contains("run sf-mod-build build", refused);
            }
            Assert.Equal(tested, Zip.Sha256(Mod(t, "MyMod-0.1.0.zip")));

            // what build runs: plugin makes dist again. A killed command's file is on no list, so it is named first
            if (killed)
            {
                Assert.Equal(ExitCodes.BadInput, RunApp(env, out var named, "plugin", sfmod, "--game", game));
                Assert.Contains("holds \"MyMod_table.txt\", which", named);
                Assert.Contains("in a run that was stopped", named);
                File.Delete(Mod(t, "dist", "MyMod_table.txt"));
            }
            RunOk(env, "plugin", sfmod, "--game", game);
            Assert.False(File.Exists(Mark(t)));
            Assert.False(File.Exists(Mod(t, "dist", "MyMod_table.txt")));
            RunOk(env, "pack", sfmod, "--game", game);
            RunOk(env, "zip", sfmod);
        }
    }

    // plugin ended OK and left its mark, so pack refused after every good run: the project was loaded again between the
    // builder and the commands, and that load failed
    [Fact]
    public void PluginThatEndsOkLeavesNoMarkWhenTheProjectCouldNotBeReadInBetween()
    {
        var (t, sfmod, game, env) = SetupUnfinished();
        using (t)
        {
            var json = File.ReadAllText(sfmod);
            env.ExecResult = Steered(t, "good", at => File.WriteAllText(sfmod, at == "builder" ? "{" : json));
            RunOk(env, "plugin", sfmod, "--game", game);
            Assert.False(File.Exists(Mark(t)));
            env.ExecResult = Steered(t, "good");
            RunOk(env, "pack", sfmod, "--game", game);
            RunOk(env, "zip", sfmod);
            RunOk(env, "plugin", sfmod, "--game", game);   // the command's file is on dist's list
        }
    }

    // Archive2 failed, no command had started: nothing of a command is in dist
    [Fact]
    public void ACommandThatNeverStartedCanBeTakenOutAfterAFailedPack()
    {
        var (t, sfmod, game, env) = SetupUnfinished();
        using (t)
        {
            GoodBuild(t, sfmod, game, env);
            RunOk(env, "plugin", sfmod, "--game", game);
            env.ExecResult = Steered(t, "archive2");
            Assert.Equal(ExitCodes.Failed, RunApp(env, out _, "pack", sfmod, "--game", game));
            env.ExecResult = Steered(t, "good");
            File.WriteAllText(sfmod, File.ReadAllText(sfmod).Replace("[\"python\", \"table.py\", \"{dist}\"]", ""));
            RunOk(env, "pack", sfmod, "--game", game);
            RunOk(env, "zip", sfmod);
        }
    }

    // 0.4.0 to 0.12.0: zip took what a failed steps.afterPack command had left half done, and kit took that zip
    [Theory]
    [InlineData("archive2", false)]
    [InlineData("afterPack", false)]
    [InlineData("archive2", true)]
    [InlineData("afterPack", true)]
    public void ZipAndKitRefuseWhatAFailedOrKilledPackLeft(string at, bool killed)
    {
        // once a command has started, pack can't run again by itself (AFailedAfterPackCommandNeedsABuild)
        foreach (var next in at == "afterPack" ? new[] { "plugin" } : new[] { "pack", "plugin" })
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
                    Assert.Contains(at == "afterPack" ? "run sf-mod-build build" : "run sf-mod-build pack until it ends OK", refused);
                }
                Assert.Equal(tested, Zip.Sha256(Mod(t, "MyMod-0.1.0.zip")));

                // pack may run again, and so may plugin, whose dist holds the command's file (on no list after a kill)
                if (killed && at == "afterPack") File.Delete(Mod(t, "dist", "MyMod_table.txt"));
                RunOk(env, next, sfmod, "--game", game);
                if (next == "plugin") Assert.False(File.Exists(Mod(t, "dist", "MyMod_table.txt")));
                RunOk(env, "pack", sfmod, "--game", game);
                Assert.False(File.Exists(Mark(t)));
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
            var mark = Mark(t);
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
                Assert.Contains("\"my notes.txt\", which", output);   // a file the killed command made for the first time is named too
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
            Assert.DoesNotContain(Directory.GetFiles(Mod(t, "creations-out")), f => f.Contains("unfinished"));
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
            Assert.False(File.Exists(Mark(t)));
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
                open = new FileStream(Mark(t), FileMode.Open, FileAccess.Read, FileShare.Read);
                return FakeDotnet(exe, args, wd);
            };
            var code = RunApp(env, out var output, "plugin", sfmod, "--game", game);
            open!.Dispose();
            Assert.Equal(ExitCodes.BadInput, code);
            Assert.Contains("can't be deleted", output);
            Assert.Contains("and run sf-mod-build build", output);   // after an afterPack command, pack by itself is refused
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
            var mark = Mark(t);
            try { File.CreateSymbolicLink(mark, target); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; } // this account can't make links; Linux tests it
            env.ExecResult = (_, _, _) => new ProcessResult(1, "");
            Assert.Equal(ExitCodes.Failed, RunApp(env, out _, "plugin", sfmod, "--game", game));
            Assert.Equal("the user's", File.ReadAllText(target));
            Assert.Null(new FileInfo(mark).LinkTarget);
        }
    }
}

// The family table: each step failed and each step killed, then voice, pack, zip and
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
                case "WwiseConsole" when at == "voice: Wwise makes nothing":
                    return Done(at, _ => { });   // nothing is written; killed, this is a stop while Wwise converts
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

    static Rig FamilyRig()
    {
        var r = new Rig(FamilyJson);
        r.T.File(Path.Combine("mod", "Scripts", "Source", "MYM", "Alpha.psc"), "ScriptName MYM:Alpha extends Quest\n");
        r.T.File(Path.Combine("mod", "Builder", "Builder.csproj"), "<Project />");
        r.T.File(Path.Combine("mod", "store.txt"), "made-up text");
        foreach (var x in new[] { "dotnet", "python" }) r.T.File(Path.Combine("bin", Fake.ExeName(x)));
        r.Env.Vars["LOCALAPPDATA"] = r.Env.Vars["XDG_DATA_HOME"] = r.T.Dir("appdata");
        r.Env.Vars["SOURCE_DATE_EPOCH"] = "1796119200";
        ZipCheckBuildTests.CompileVanillaZip(r.Game);
        return r;
    }

    /// <summary>Every step by itself, all OK. Returns the zip's SHA-256.</summary>
    static string BuildFamily(Rig r, Func<string, string, string, ProcessResult> real)
    {
        Steer(r, real, null);
        foreach (var step in new[] { "compile", "plugin", "voice", "pack", "zip" })
            Assert.True(Command(r, step, "", out var output) == ExitCodes.Ok, output);
        return Zip.Sha256(r.Mod("MyMod-0.1.0.zip"));
    }

    // zip and kit go ahead with the last good archives after a failed compile or voice, so they say that they do
    [Theory]
    [InlineData("compile")]
    [InlineData("voice")]
    [InlineData("compile and voice")]
    public void ZipAndKitWarnThatTheArchivesAreFromBeforeAFailedStep(string failed)
    {
        using var r = FamilyRig();
        var real = r.Env.ExecResult!;
        var tested = BuildFamily(r, real);
        string[] Warnings(string step)
        {
            Assert.True(Command(r, step, tested, out var output) == ExitCodes.Ok, output);
            var lines = output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            Assert.StartsWith("RESULT: OK, ", lines[^1]);
            if (step == "kit") Directory.Delete(r.Mod("up"), recursive: true);
            return lines.Where(x => x.StartsWith("WARNING", StringComparison.Ordinal)).ToArray();
        }
        Assert.Empty(Warnings("zip"));
        Assert.Empty(Warnings("kit"));

        var marks = new List<string>();
        foreach (var step in failed.Split(" and "))
        {
            if (step == "voice") r.Wav("npcfmyvoice", "0001A2B3", Rejected);
            Steer(r, real, step);
            Assert.True(Command(r, step, "", out var ran) == ExitCodes.Failed, ran);
            marks.Add(step == "voice" ? r.Mod(".build", "voice", "voice-unfinished.txt") : r.Mod(".build", "stage", "compile-unfinished.txt"));
            Assert.True(File.Exists(marks[^1]));
        }
        foreach (var (command, pack) in new[] { ("zip", "the last pack"), ("kit", "an earlier pack") })
        {
            var warning = Assert.Single(Warnings(command));
            Assert.StartsWith($"WARNING  the last {failed} ", warning);
            Assert.All(marks, m => Assert.Contains(m, warning));
            Assert.Contains($"the archives in MyMod-0.1.0.zip are from {pack} that ended OK before", warning);
            Assert.Contains($"run sf-mod-build {failed.Replace(" and ", " and sf-mod-build ")} until", warning);
        }
        Assert.Equal(tested, Zip.Sha256(r.Mod("MyMod-0.1.0.zip")));
    }

    // pack couldn't empty its staging folder: dist is as the last good pack left it, so zip and kit still take it, and say so
    [Fact]
    public void ZipAndKitWarnThatTheArchivesAreFromBeforeAPackThatChangedNothing()
    {
        using var r = FamilyRig();
        var real = r.Env.ExecResult!;
        var tested = BuildFamily(r, real);
        var mark = r.Mod("dist-unfinished.txt");
        var staged = Directory.GetFiles(r.Mod(".build", "stage", "pack"), "*.wem", SearchOption.AllDirectories).Single();
        using (new Held(staged))
        {
            Assert.True(Command(r, "pack", "", out var output) == ExitCodes.BadInput, output);
            Assert.Contains("can't be emptied", output);
        }
        foreach (var (command, pack) in new[] { ("zip", "the last pack"), ("kit", "an earlier pack") })
        {
            Assert.True(Command(r, command, tested, out var output) == ExitCodes.Ok, output);
            var warning = Assert.Single(output.Split('\n', StringSplitOptions.TrimEntries), x => x.StartsWith("WARNING", StringComparison.Ordinal));
            Assert.StartsWith($"WARNING  the last pack step didn't end OK (left: {mark}), so the archives in MyMod-0.1.0.zip are from {pack} that ended OK before that. Fix: run sf-mod-build pack until it ends OK, then zip again", warning);
        }
        Directory.Delete(r.Mod("up"), recursive: true);
        Assert.Equal(tested, Zip.Sha256(r.Mod("MyMod-0.1.0.zip")));
        // the other steps run, as after any pack that failed before a steps.afterPack command
        Assert.True(Command(r, "voice", "", out var voice) == ExitCodes.Ok, voice);

        // the next pack gets as far as dist and fails there: from then on zip and kit refuse
        Steer(r, real, "pack");
        Assert.Equal(ExitCodes.Failed, Command(r, "pack", "", out _));
        foreach (var command in new[] { "zip", "kit" })
        {
            Assert.Equal(ExitCodes.BadInput, Command(r, command, tested, out var refused));
            Assert.Contains("(the last pack step didn't end OK", refused);
        }
        // and a pack that is stopped at its staging folder after that doesn't make them go ahead
        using (new Held(staged)) Assert.Equal(ExitCodes.BadInput, Command(r, "pack", "", out _));
        Assert.Equal(ExitCodes.BadInput, Command(r, "zip", "", out _));
        Assert.Equal(tested, BuildFamily(r, real));
        Assert.False(File.Exists(mark));
    }

    // compile deleted its mark with the rest of the stage, and left the .pex it couldn't delete: pack then took it
    [Fact]
    public void PackRefusesAPexThatCompileCouldNotDelete()
    {
        using var r = FamilyRig();
        BuildFamily(r, r.Env.ExecResult!);
        var pex = r.Mod(".build", "stage", "Scripts", "MYM", "Alpha.pex");
        var folder = Path.GetDirectoryName(pex)!;
        // an open file can't be deleted on Windows; elsewhere, one in a read-only folder
        using (var open = OperatingSystem.IsWindows() ? new FileStream(pex, FileMode.Open, FileAccess.Read, FileShare.Read) : null)
        {
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            Assert.True(Command(r, "compile", "", out var output) == ExitCodes.BadInput, output);
            Assert.Contains("can't be emptied", output);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        Assert.True(File.Exists(pex));
        Assert.Equal(ExitCodes.BadInput, Command(r, "pack", "", out var refused));
        Assert.Contains("(the last compile didn't end OK", refused);
        BuildFamily(r, r.Env.ExecResult!);
    }

    // stopped while it emptied the stage, compile left no mark and every old .pex, and pack took them: so the mark is
    // written before the first delete (here it can't be, and nothing is deleted)
    [Fact]
    public void CompileWritesItsMarkBeforeItEmptiesTheStage()
    {
        using var r = FamilyRig();
        BuildFamily(r, r.Env.ExecResult!);
        var pex = r.Mod(".build", "stage", "Scripts", "MYM", "Alpha.pex");
        var mark = r.Mod(".build", "stage", "compile-unfinished.txt");
        Directory.CreateDirectory(mark);
        Assert.True(Command(r, "compile", "", out var output) == ExitCodes.BadInput, output);
        Assert.Contains($"RESULT: CANNOT COMPILE ({mark} can't be written", output);
        Assert.True(File.Exists(pex));
        Directory.Delete(mark);
        BuildFamily(r, r.Env.ExecResult!);
    }

    // compile unpacks the game's scripts before it compiles; when that failed it left no mark, and pack took the old scripts
    [Fact]
    public void CompileWritesItsMarkBeforeItUnpacksTheGamesScripts()
    {
        using var r = FamilyRig();
        BuildFamily(r, r.Env.ExecResult!);
        var vanilla = r.T.Dir(Path.Combine("appdata", "sf-mod-build", "vanilla"));
        Directory.Delete(vanilla, recursive: true);
        File.WriteAllText(vanilla, "a file where the folder goes");
        Assert.True(Command(r, "compile", "", out var output) == ExitCodes.BadInput, output);
        Assert.Contains("the game's script sources couldn't be unpacked", output);
        Assert.Equal(ExitCodes.BadInput, Command(r, "pack", "", out var refused));
        Assert.Contains("(the last compile didn't end OK", refused);
        File.Delete(vanilla);
        BuildFamily(r, r.Env.ExecResult!);
    }

    // compile writes its mark before it empties the stage, so a link there (a mod's files may come with one) isn't gone yet
    [Fact]
    public void CompileReplacesALinkInItsMarksPlaceAndKeepsItsTarget()
    {
        using var r = FamilyRig();
        var target = r.T.File("outside.txt", "the user's");
        Directory.CreateDirectory(r.Mod(".build", "stage"));
        try { File.CreateSymbolicLink(r.Mod(".build", "stage", "compile-unfinished.txt"), target); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; } // this account can't make links; Linux tests it
        BuildFamily(r, r.Env.ExecResult!);
        Assert.Equal("the user's", File.ReadAllText(target));
    }

    // the stage may be a link: only the link goes, never what is in the folder it points to
    [Fact]
    public void CompileNeverEmptiesOrMarksTheFolderALinkedStagePointsTo()
    {
        using var r = FamilyRig();
        var outside = r.T.File(Path.Combine("outside", "notes.txt"), "the user's");
        Directory.CreateDirectory(r.Mod(".build"));
        try { Directory.CreateSymbolicLink(r.Mod(".build", "stage"), Path.GetDirectoryName(outside)!); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; } // this account can't make links; Linux tests it
        BuildFamily(r, r.Env.ExecResult!);
        Assert.Equal(new[] { outside }, Directory.GetFileSystemEntries(Path.GetDirectoryName(outside)!));
    }

    [Theory]
    [InlineData("compile", "voice ok, pack refuses, zip ok, kit ok")]
    [InlineData("plugin", "voice refuses, pack refuses, zip refuses, kit refuses")]
    [InlineData("steps.afterPlugin", "voice refuses, pack refuses, zip refuses, kit refuses")]
    [InlineData("voice", "pack refuses, zip ok, kit ok")]
    [InlineData("voice: Wwise makes nothing", "pack refuses, zip ok, kit ok")]
    [InlineData("pack", "voice ok, pack ok, zip refuses, kit refuses")]
    [InlineData("steps.afterPack", "voice refuses, pack refuses, zip refuses, kit refuses")]
    public void NoStepByItselfEndsOkWithWhatAStoppedStepLeft(string stopped, string table)
    {
        foreach (var killed in new[] { false, true })
        {
            using var r = FamilyRig();
            var real = r.Env.ExecResult!;
            string Build() => BuildFamily(r, real);
            var tested = Build();

            var wav = File.ReadAllText(r.Mod("Voice", "npcfmyvoice", "0001A2B3.wav"));
            var voice = stopped.StartsWith("voice", StringComparison.Ordinal);
            if (voice) r.Wav("npcfmyvoice", "0001A2B3", Rejected);
            Dictionary<string, byte[]>? left = null;
            Steer(r, real, stopped, killed ? files => left = files : null);
            var run = stopped switch { "steps.afterPlugin" => "plugin", "steps.afterPack" => "pack", _ => voice ? "voice" : stopped };
            var code = Command(r, run, "", out var ran);
            Assert.True(code == (killed && !stopped.StartsWith("voice:", StringComparison.Ordinal) ? ExitCodes.Ok : ExitCodes.Failed), ran);
            left ??= Snapshot(r);
            Steer(r, real, null);
            var ends = new List<string>();
            foreach (var step in new[] { "voice", "pack", "zip", "kit" })
            {
                if (voice && step == "voice") continue;   // the WAV is still the rejected one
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
